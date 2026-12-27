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
    // Rooms and hallways of a native dungeon that plays (activation PR 2, step 9; Renovation-And-Occupied-Building-Design-2026-12-23.md,
    // section 7). The building rules and prices are those of the current game: the steps come from its own building draft.
    public partial class H1F4RecoveryIntegrationTests
    {
        const string Rectangle = "spatial.room.rectangle", Chamber = "spatial.room.large_chamber", Basic = "spatial.room.basic";
        const double RoomPrice = 100, HallPrice = 5, RefundShare = 0.75; // structural_economy.json; checked below.

        sealed class MemoryDraftStore : IDungeonDraftStore
        {
            internal byte[] Bytes;
            public bool OutcomeUnknown => false;
            public byte[] Read() => Bytes;
            public bool Write(byte[] expected, byte[] next) { Bytes = next; return true; }
            public bool Delete(byte[] expected) { Bytes = null; return true; }
        }

        // One building draft of the current game over the running dungeon, made with the commands that its screens use.
        sealed class Builder
        {
            readonly MemoryDraftStore store = new MemoryDraftStore();
            internal readonly TransactionalDungeonDraft Draft;
            internal string Floor;
            readonly SpatialContentCatalog OccupiedCatalog;

            internal Builder(OccupiedRootBench bench, string floor = null)
            {
                OccupiedCatalog = bench.Fixture.Production.Catalog;
                Floor = floor ?? bench.First;
                var rules = new DungeonDraftContext(bench.Fixture.Production, bench.Inputs.Configuration, bench.Inputs.Occupancy, bench.Profile,
                    bench.Inputs.Compatibility, bench.Fixture.RemovalPolicy) { Native = true };
                Draft = TransactionalDungeonDraft.Create(OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).validatedCanonicalSpatialState, rules, store);
                Assert.That(Draft, Is.Not.Null);
                Assert.That(Draft.FlushNext(), Is.True);
            }

            internal SavedSpatialFloor Now => Draft.ReadModel.Floors.Single(floor => floor.FloorInstanceId == Floor);
            string Node(string id) => (Now.Layout.Nodes.SingleOrDefault(node => node.RoomInstanceId == id) ??
                Now.Layout.Nodes.Single(node => id == "entrance" ? node.Kind == FloorRouteNodeKind.Entrance : id == "exit" && node.Kind == FloorRouteNodeKind.Completion)).NodeId;
            internal string Fixed(FixedSpatialStructureKind kind) => Now.FixedStructures.Single(item => item.Kind == kind).FixedStructureInstanceId;
            internal FloorRouteEdge Edge(string from, string to) => Now.Layout.Edges.Single(edge => edge.SourceNodeId == Node(from) && edge.DestinationNodeId == Node(to));

            internal string Place(string room, int x, int y, CardinalOrientation turned = CardinalOrientation.Zero)
            {
                var before = Now.Layout.Rooms.Select(item => item.RoomInstanceId).ToArray();
                Assert.That(Draft.PlaceIndependentRoom(new IndependentRoomPlacementRequest { FloorInstanceId = Floor, RoomDefinitionId = room,
                    Anchor = new TileCoordinate(x, y), Orientation = turned }), Is.True, Draft.Reason);
                Assert.That(Draft.FlushNext(), Is.True);
                return Now.Layout.Rooms.Select(item => item.RoomInstanceId).Except(before).Single();
            }

            // The rooms in the order of the visit, between "entrance" and "exit".
            internal string[] Order()
            {
                var order = new List<string> { "entrance" };
                string here = Node("entrance");
                for (; ; )
                {
                    here = Now.Layout.Edges.Single(edge => edge.Classification == RouteClassification.Required && edge.SourceNodeId == here).DestinationNodeId;
                    var node = Now.Layout.Nodes.Single(item => item.NodeId == here);
                    if (node.Kind == FloorRouteNodeKind.Completion) { order.Add("exit"); return order.ToArray(); }
                    order.Add(node.RoomInstanceId);
                }
            }

            string Try(StructuralRouteRenovation step)
            {
                step.FloorInstanceId = Floor;
                if (!Draft.AcceptRenovation(step)) return Draft.Reason;
                Assert.That(Draft.FlushNext(), Is.True);
                return null;
            }
            void Must(StructuralRouteRenovation step) => Assert.That(Try(step), Is.Null, step.Kind + " " + step.TargetId + step.SourceNodeId);

            internal void Move(string structure, int x, int y, CardinalOrientation turned = CardinalOrientation.Zero) => Must(new StructuralRouteRenovation {
                Kind = StructuralRouteRenovationKind.MoveStructure, TargetId = structure, Anchor = new TileCoordinate(x, y), Orientation = turned });
            internal string TryMove(string structure, int x, int y, CardinalOrientation turned) => Try(new StructuralRouteRenovation {
                Kind = StructuralRouteRenovationKind.MoveStructure, TargetId = structure, Anchor = new TileCoordinate(x, y), Orientation = turned });
            internal string TryRemove(string room) => Try(new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.RemoveRoom, TargetId = room });
            internal void Remove(string room) => Assert.That(TryRemove(room), Is.Null);
            internal void Cut(string from, string to) => Must(new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Disconnect, TargetId = Edge(from, to).EdgeId });
            internal void CutEdge(string edge) => Must(new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Disconnect, TargetId = edge });
            internal bool TryPlace(string room, int x, int y, CardinalOrientation turned, out string added)
            {
                var before = Now.Layout.Rooms.Select(item => item.RoomInstanceId).ToArray();
                bool placed = Draft.PlaceIndependentRoom(new IndependentRoomPlacementRequest { FloorInstanceId = Floor, RoomDefinitionId = room,
                    Anchor = new TileCoordinate(x, y), Orientation = turned });
                if (placed) Assert.That(Draft.FlushNext(), Is.True);
                added = placed ? Now.Layout.Rooms.Select(item => item.RoomInstanceId).Except(before).Single() : null;
                return placed;
            }
            // The first straight side branch of this length that the rules of the current game allow.
            internal string TryBranch(string room, int tiles)
            {
                string node = Node(room), reason = "no place";
                foreach (var opening in AuthoredRouteGeometry.Openings(Now, node, OccupiedCatalog))
                {
                    var step = opening.Facing == CardinalOrientation.Zero ? (X: 0, Y: 1) : opening.Facing == CardinalOrientation.Ninety ? (X: 1, Y: 0) :
                        opening.Facing == CardinalOrientation.OneEighty ? (X: 0, Y: -1) : (X: -1, Y: 0);
                    var passage = Enumerable.Range(1, tiles).Select(at => new TileCoordinate(opening.World.X + at * step.X, opening.World.Y + at * step.Y)).ToArray();
                    reason = Try(new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.ConnectBranch, SourceNodeId = node,
                        Connections = new[] { new AuthoredRouteGeometry { SourcePointId = opening.Id, DestinationPointId = string.Empty, Passage = passage } } });
                    if (reason == null) return null;
                }
                return reason;
            }
            internal FloorRouteEdge Branch => Now.Layout.Edges.Single(edge => edge.Classification == RouteClassification.Optional);
            internal void Reset() => Must(new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Reset });
            internal void Retire(string edge) => Must(new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Retire, TargetId = edge });
            internal void Return(string item) => Must(new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.ReturnCorridorContent, TargetId = item });

            // The cheapest hallway that the current game suggests.
            internal bool TryConnect(string from, string to)
            {
                var wanted = new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Connect, FloorInstanceId = Floor,
                    SourceNodeId = Node(from), DestinationNodeId = Node(to) };
                var geometry = Draft.SuggestRenovation(wanted, _ => 0d);
                if (geometry == null) return false;
                wanted.Connections = new[] { geometry };
                Must(wanted);
                return true;
            }
            internal void Connect(params string[] route)
            {
                for (int index = 1; index < route.Length; index++) Assert.That(TryConnect(route[index - 1], route[index]), Is.True, route[index - 1] + " to " + route[index]);
            }
            // Puts the exit where a hallway from this room reaches it, starting at the given place.
            internal void ExitBehind(string room, int x, int y)
            {
                string exit = Fixed(FixedSpatialStructureKind.CompletionTerminal);
                foreach (var place in Enumerable.Range(0, 14 * 14).Select(index => (X: index % 14, Y: index / 14)).OrderBy(p => Math.Abs(p.X - x) + Math.Abs(p.Y - y)))
                    if (TryMove(exit, place.X, place.Y, CardinalOrientation.Zero) == null && TryConnect(room, "exit")) return;
                Assert.Fail("No place for the exit behind " + room);
            }
            internal int Tiles => Now.Layout.Edges.Sum(edge => edge.CorridorTiles.Length);

            internal DungeonDraftCommand[] Steps => DungeonDraftFormat.Parse(store.Bytes).Commands.Select((command, index) =>
                FineBuildingIntent.From(command).Command(index + 1L)).ToArray();
            internal DungeonDraftCommand[] Then(params FineRoomContentIntent[] changes)
            {
                var steps = Steps;
                return steps.Concat(changes.Select((change, index) => change.Command(steps.Length + index + 1L))).ToArray();
            }
        }

        static void Build(OccupiedRootBench bench, params DungeonDraftCommand[] draft)
        {
            // The journal as the store on disk writes and reads it.
            byte[] journal = Journal(bench, bench.Dungeon.Layout(), draft);
            CollectionAssert.AreEqual(journal, DungeonDraftFormat.Encode(DungeonDraftFormat.Parse(journal)));
            var trial = bench.Dungeon.Copy();
            trial.Apply(FineNativeBootstrap.PlayerActionKind.RoomContent, journal, bench.Validated);
            bench.Dungeon = trial;
            bench.Dungeon.StartVisitors(bench.Validated);
            if (bench.Saves) bench.Save();
        }

        // Why a draft cannot be saved, or null.
        static string Blocked(OccupiedRootBench bench, params DungeonDraftCommand[] draft)
        {
            string reason, applied = null;
            try { bench.Dungeon.PreviewDraft(draft, out reason); }
            catch (Exception error) when (error is InvalidDataException || error is InvalidOperationException) { reason = error.Message; }
            try { bench.Dungeon.Copy().Apply(FineNativeBootstrap.PlayerActionKind.RoomContent, Journal(bench, bench.Dungeon.Layout(), draft), bench.Validated); }
            catch (Exception error) when (error is InvalidDataException || error is InvalidOperationException) { applied = error.Message; }
            Assert.That(applied, Is.EqualTo(reason), "The preview says what the save does.");
            return reason;
        }

        static SavedSpatialFloor FloorNow(OccupiedRootBench bench, string floor = null) => OccupiedRootBench.RuntimeOf(bench.Dungeon.Core)
            .validatedCanonicalSpatialState.Floors.Single(item => item.FloorInstanceId == (floor ?? bench.First));
        static string[] Owned(OccupiedRootBench bench) => bench.Dungeon.Placements.Select(item => item.AssignmentId).OrderBy(id => id, StringComparer.Ordinal).ToArray();
        static double PaidFor(OccupiedRootBench bench) => bench.Dungeon.Investment.Sum(item => item.ConstructionMana + item.RenovationMana);
        static StructuralInvestmentRecord PaidFor(OccupiedRootBench bench, string structure) => bench.Dungeon.Investment.Single(item => item.StructureId == structure);

        static FineRoomPurchase InHall(OccupiedRootBench bench, string floor, string edge, int segment, string category, string option)
        {
            var saved = FloorNow(bench, floor);
            var hall = saved.Layout.Edges.Single(item => item.EdgeId == edge);
            return new FineRoomPurchase { CategoryId = category, OptionId = option, Location = new FineDraftLocation { EdgeId = edge, Segment = segment,
                EdgeLineage = FineFloorProjection.LineageOf(saved, hall, bench.Fixture.Production.Catalog) } };
        }

        static FineRoomCustodyIntent Back(OccupiedRootBench bench, string floor, string id, string room, int x, int y) => new FineRoomCustodyIntent {
            FloorInstanceId = floor, PriceIdentity = bench.Acquisition.Identity, Redeployments = new[] { new FineRoomRedeployment { AssignmentId = id,
                Location = new FineDraftLocation { RoomInstanceId = room, Segment = -1, X = x, Y = y } } } };

        // The hall of the bench is entrance, first room, exit. This puts a second room behind the first one.
        static string SecondRoom(OccupiedRootBench bench, out Builder build, string kind = Rectangle)
        {
            build = new Builder(bench);
            string room = FirstRoom(bench);
            build.Cut(room, "exit");
            build.Move(build.Fixed(FixedSpatialStructureKind.CompletionTerminal), 0, 10);
            string added = build.Place(kind, 0, 4);
            build.Connect(room, added, "exit");
            return added;
        }

        // Every building action once, each on the dungeon that the one before left, saved and opened again, with visitors.
        [Test, Timeout(840000)]
        public void H1FineRoomsAreAddedMovedTurnedAndRemovedAtTodaysPrices()
        {
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench, 1000);
            Assert.That(bench.Inputs.Economy.TryRoom(Rectangle, out double price), Is.True); Assert.That(price, Is.EqualTo(RoomPrice));
            Assert.That(bench.Inputs.Economy.RefundPercentage, Is.EqualTo(RefundShare));
            string room = FirstRoom(bench);
            Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Goblin, 7, 8), Purchase(room, TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId, 0, 14),
                Purchase(room, LootCategory, Cache, 16, 16)));
            var twin = bench.Twin();
            void Both(params DungeonDraftCommand[] draft) { Build(bench, draft); Build(twin, draft); bench.AssertSameExecution(twin); }
            void Play(int seconds)
            {
                Assert.That(twin.Admit(), Is.EqualTo(bench.Admit()));
                for (int second = 0; second < seconds; second++) { bench.Observe(); twin.Observe(); }
                bench.AssertSameExecution(twin);
            }
            string[] owned = Owned(bench);

            // Add. A draft that is not finished can neither be saved nor change anything.
            string added = SecondRoom(bench, out var build);
            for (int count = 1; count < build.Steps.Length; count++)
                Assert.That(Blocked(bench, build.Steps.Take(count).ToArray()), Is.EqualTo(StructuralEditService.RequiredRouteReason), "after step " + count);
            double before = WalletOf(bench);
            Both(build.Steps);
            Assert.That(before - WalletOf(bench), Is.EqualTo(RoomPrice + HallPrice * (build.Tiles - 1)).Within(1e-9), "The old hallway of one tile stays.");
            Assert.That(PaidFor(bench), Is.EqualTo(before - WalletOf(bench)).Within(1e-9));
            Assert.That(FloorNow(bench).Layout.Rooms.Length, Is.EqualTo(2));
            Assert.That(Owned(bench), Is.EqualTo(owned));
            Play(40);

            // Contents of the new room and of a hallway, and the visitors use the room.
            string hall = new Builder(bench).Edge(room, added).EdgeId;
            var stock = new[] { BuyItems(bench, bench.First, Purchase(added, MonsterCategory, Skeleton, 5, 12), Purchase(added, LootCategory, Cache, 0, 0)),
                BuyItems(bench, bench.First, InHall(bench, bench.First, hall, 0, TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId)) };
            Spend(bench, 900); OccupiedRootBench.RuntimeOf(twin.Dungeon.Core).structureRuntime.ManaReserve = 900;
            Both(stock.Select((change, index) => change.Command(index + 1L)).ToArray());
            owned = Owned(bench);
            string trap = bench.Dungeon.Placements.Single(item => item.Segment.HasValue).AssignmentId, skeleton = At(bench, bench.First, 5, 12);
            Play(60);

            // Turn and move. The contents go with the room. The hallway with the trap goes another way: that is the player's decision.
            Spend(bench, 900); OccupiedRootBench.RuntimeOf(twin.Dungeon.Core).structureRuntime.ManaReserve = 900;
            build = new Builder(bench);
            build.Cut(room, added); build.Cut(added, "exit");
            build.Move(added, 0, 0, CardinalOrientation.Ninety);
            build.Move(build.Fixed(FixedSpatialStructureKind.CompletionTerminal), 0, 5);
            build.Connect(room, added, "exit");
            Assert.That(Blocked(bench, build.Steps), Is.EqualTo(CorridorRenovationConsequences.UnresolvedReason));
            build.Return(trap);
            before = WalletOf(bench);
            Both(build.Steps);
            double paid = before - WalletOf(bench);
            TestContext.WriteLine($"Turned and moved for {paid}, tiles {build.Tiles}");
            Assert.That(paid, Is.GreaterThan(0));
            Assert.That(Owned(bench), Is.EqualTo(owned), "Nothing is lost or doubled.");
            Assert.That(bench.Dungeon.Placements.Single(item => item.AssignmentId == trap).InCustody, Is.True);
            Assert.That(bench.Dungeon.Placements.Single(item => item.AssignmentId == skeleton).Local, Is.EqualTo(new FineCell(5, 12)), "Its place in the room.");
            Play(60);

            // Remove the first room, which was free. Its contents are in storage, and what was paid for hallways is refunded in part.
            Spend(bench, 500); OccupiedRootBench.RuntimeOf(twin.Dungeon.Core).structureRuntime.ManaReserve = 500;
            build = new Builder(bench);
            build.Remove(room);
            Assert.That(Blocked(bench, build.Steps), Is.EqualTo(StructuralEditService.RequiredRouteReason));
            build.Connect("entrance", added);
            string goblin = At(bench, bench.First, 7, 8);
            var final = build.Then(Back(bench, bench.First, goblin, added, 0, 20));
            var quotes = bench.Dungeon.PreviewDraft(final, out string obstacle).Select(effect => effect.Quote).ToArray();
            Assert.That(obstacle, Is.Null);
            before = WalletOf(bench);
            Both(final);
            TestContext.WriteLine($"Removed: cost {quotes[0].Cost}, refund {quotes[0].Refund}, now {WalletOf(bench) - before}");
            Assert.That(WalletOf(bench) - before, Is.EqualTo(quotes.Sum(quote => quote.Refund - quote.Cost)).Within(1e-9));
            Assert.That(Owned(bench), Is.EqualTo(owned));
            Assert.That(FloorNow(bench).Layout.Rooms.Single().RoomInstanceId, Is.EqualTo(added));
            Assert.That(At(bench, bench.First, 0, 20), Is.EqualTo(goblin), "Out of storage into the other room, in the same draft.");
            Assert.That(new Builder(bench).TryRemove(added), Is.EqualTo(StructuralDeletionService.MinimumRoomReason));
            AssertPlayerText(StructuralDeletionService.MinimumRoomReason);
            Play(60);
        }

        // What comes back for a removed room is the share of the current game, once, and nothing for a room that is only drafted.
        [Test, Timeout(600000)]
        public void H1FineARemovedRoomGivesItsShareBackOnce()
        {
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench, 1000);
            string room = FirstRoom(bench);
            double start = WalletOf(bench);
            string added = SecondRoom(bench, out var build);
            // Placed and removed in one draft: only what is built in the end costs mana.
            build.Remove(added);
            build.Connect(room, "exit");
            double untouched = bench.Dungeon.PreviewDraft(build.Steps, out _).Single().Quote.Cost;
            Assert.That(untouched, Is.EqualTo(HallPrice * (build.Tiles - 1)).Within(1e-9), "Only the longer hallway.");

            added = SecondRoom(bench, out build);
            Build(bench, build.Steps);
            double paid = start - WalletOf(bench);
            int halls = build.Tiles - 1;
            Assert.That(paid, Is.EqualTo(RoomPrice + HallPrice * halls).Within(1e-9));
            build = new Builder(bench);
            build.Remove(added);
            build.Move(build.Fixed(FixedSpatialStructureKind.CompletionTerminal), 5, 10);
            build.Connect(room, "exit");
            double before = WalletOf(bench);
            Build(bench, build.Steps);
            Assert.That(WalletOf(bench) - before, Is.EqualTo(Math.Floor(paid * RefundShare)).Within(1e-9));
            Assert.That(PaidFor(bench), Is.Zero);
            // Building and removing it again never earns anything.
            for (int round = 0; round < 3; round++)
            {
                before = WalletOf(bench);
                added = SecondRoom(bench, out build); Build(bench, build.Steps);
                build = new Builder(bench); build.Remove(added);
                build.Move(build.Fixed(FixedSpatialStructureKind.CompletionTerminal), 5, 10); build.Connect(room, "exit");
                Build(bench, build.Steps);
                Assert.That(WalletOf(bench), Is.LessThan(before));
            }
            // A dungeon that cannot pay for it says so, and nothing happens.
            Spend(bench, 50);
            SecondRoom(bench, out build);
            Assert.That(Blocked(bench, build.Steps), Is.EqualTo(StructuralEconomyService.InsufficientReason));
            Assert.That(WalletOf(bench), Is.EqualTo(50));
        }

        // Review 2, A1 rule 1 for building: loot stands in front of the new door. The draft says so and cannot be saved, until
        // the loot is moved in the same draft.
        [Test, Timeout(600000)]
        public void H1FineBuildingThatClosesAWayIsRefusedUntilTheWayIsClear()
        {
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench, 900);
            string room = FirstRoom(bench);
            // Loot along the west wall of the first room fills one tile of it. The way from the south door to the north door is free.
            Change(bench, BuyItems(bench, bench.First, Purchase(room, LootCategory, Cache, 0, 1), Purchase(room, LootCategory, Cache, 0, 3)));
            var loot = new[] { At(bench, bench.First, 0, 1), At(bench, bench.First, 0, 3) };
            var build = new Builder(bench);
            build.Cut(room, "exit");
            build.Move(build.Fixed(FixedSpatialStructureKind.CompletionTerminal), 10, 10);
            string added = build.Place(Rectangle, 1, 5);
            string reason = null;
            // The two rooms touch at the west wall, so the door is somewhere along the loot.
            foreach (string opening in new[] { "perimeter.west.0", "west", "west.2", "perimeter.west.3" })
            {
                var trial = new Builder(bench);
                trial.Cut(room, "exit"); trial.Move(trial.Fixed(FixedSpatialStructureKind.CompletionTerminal), 0, 10);
                added = trial.Place(Rectangle, 1, 5);
                var openings = AuthoredRouteGeometry.Openings(trial.Now, trial.Now.Layout.Nodes.Single(node => node.RoomInstanceId == added).NodeId, bench.Fixture.Production.Catalog)
                    .Select(value => value.Id).ToArray();
                string there = openings.FirstOrDefault(point => trial.Draft.PreviewRenovation(Door(trial, room, added, opening, point)).IsValid);
                if (there == null) { TestContext.WriteLine(opening + ": no door"); continue; }
                Assert.That(trial.Draft.AcceptRenovation(Door(trial, room, added, opening, there)) && trial.Draft.FlushNext(), Is.True);
                trial.Connect(added, "exit");
                string found = Blocked(bench, trial.Steps);
                TestContext.WriteLine($"{opening} to {there}: {found}");
                if (found == null) continue;
                reason = found; build = trial;
                Assert.That(found, Is.EqualTo(FineNativeRoomContent.WayClosedReason).Or.EqualTo(FineNativeRoomContent.LootUnreachableReason));
                AssertPlayerText(found);
                var cleared = trial.Then(Shift(bench, bench.First, loot[0], 16, 1), Shift(bench, bench.First, loot[1], 16, 6));
                Assert.That(Blocked(bench, cleared), Is.Null);
            }
            Assert.That(reason, Is.Not.Null, "One of the doors opens onto the loot.");
            // A change that no longer has a place says so.
            build = new Builder(bench);
            build.Cut(room, "exit"); build.Move(build.Fixed(FixedSpatialStructureKind.CompletionTerminal), 0, 10);
            added = build.Place(Rectangle, 0, 4);
            build.Connect(room, added, "exit");
            build.Remove(room); build.Connect("entrance", added);
            Assert.That(Blocked(bench, build.Then(Shift(bench, bench.First, loot[0], 16, 1))), Is.EqualTo(FineNativeBootstrap.ChangeWithoutPlaceReason));
            AssertPlayerText(FineNativeBootstrap.ChangeWithoutPlaceReason);
        }

        // The moved test of review 2 (B4, B9): the player changes the room in which a monster walks back to its post.
        [Test, Timeout(600000)]
        public void H1FineARoomIsRenovatedWhileItsMonsterWalksBack([Values("moved", "turned", "other hallway", "removed", "other room removed", "room added")] string what)
        {
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench, 1000);
            string room = FirstRoom(bench), added = SecondRoom(bench, out var build);
            Build(bench, build.Steps);
            Spend(bench, 900);
            Change(bench, BuyItems(bench, bench.First, Purchase(added, MonsterCategory, Goblin, 1, 20), Purchase(added, MonsterCategory, Goblin, 11, 20),
                Purchase(room, MonsterCategory, Skeleton, 16, 16)));
            Spend(bench, 900);
            string one = At(bench, bench.First, 1, 20), other = At(bench, bench.First, 11, 20), third = At(bench, bench.First, 16, 16);
            string[] owned = Owned(bench);
            NoVisitors(bench);
            Leave(bench, (one, 1, 2), (third, 16, 2));
            Play(bench, 1000);
            var before = Stand(bench);
            FineCell Local(string monster, Dictionary<string, (string Floor, FineCell[] Cells)> stand, string inside)
            {
                var corner = FloorNow(bench).Layout.Rooms.Single(item => item.RoomInstanceId == inside).Anchor;
                var place = Lowest(stand[monster].Cells);
                return new FineCell(place.X - corner.X * FineProjection.Scale, place.Y - corner.Y * FineProjection.Scale);
            }
            var way = Local(one, before, added);
            Assert.That(AtPost(bench, one) || AtPost(bench, third), Is.False);

            build = new Builder(bench);
            if (what == "other room removed") { build.Remove(room); build.Connect("entrance", added); }
            else if (what == "removed") { build.Remove(added); build.Connect(room, "exit"); }
            else if (what == "room added")
            {
                bool done = false;
                for (int place = 0; !done && place < 12 * 12 * 6; place++)
                {
                    build = new Builder(bench);
                    build.Cut("entrance", room);
                    int hall = place / 144 % 3 * 4; // Another place for the entrance, then every place for the room.
                    done = build.TryMove(build.Fixed(FixedSpatialStructureKind.Entrance), hall, 0, CardinalOrientation.Zero) == null &&
                        build.TryPlace(Rectangle, place % 12, place / 12 % 12, place >= 432 ? CardinalOrientation.Ninety : CardinalOrientation.Zero, out string front) &&
                        build.TryConnect("entrance", front) && build.TryConnect(front, room);
                }
                Assert.That(done, Is.True, "No place in front.");
            }
            else
            {
                build.Cut(added, "exit");
                if (what != "other hallway") build.Cut(room, added);
                if (what == "moved") build.Move(added, 0, 0);
                if (what == "turned") build.Move(added, 0, 0, CardinalOrientation.Ninety);
                if (what != "other hallway") build.Connect(room, added);
                build.ExitBehind(added, what == "other hallway" ? 1 : 5, what == "other hallway" ? 10 : 0);
            }
            Assert.That(Blocked(bench, build.Steps), Is.Null);
            Build(bench, build.Steps);
            Assert.That(Owned(bench), Is.EqualTo(owned));
            var after = Stand(bench);
            TestContext.WriteLine($"{what}: {way.X}:{way.Y} then " + string.Join(" ", after.Select(pair => $"{pair.Key.Substring(pair.Key.Length - 4)}@{Lowest(pair.Value.Cells).X}:{Lowest(pair.Value.Cells).Y}")));
            if (what == "removed") { Assert.That(after.ContainsKey(one) || after.ContainsKey(other), Is.False, "In storage."); }
            else if (what != "turned") Assert.That(Local(one, after, added), Is.EqualTo(way), "It goes on from where it was in its room.");
            if (what == "other room removed") Assert.That(after.ContainsKey(third), Is.False);
            else Assert.That(after[third].Cells, Is.EqualTo(before[third].Cells), "The monster of the other room goes on.");
            // Every one of them stands in its own room, on free ground, and comes home; opened from the disk they do the same.
            var twin = bench.Twin();
            for (int second = 0; bench.Dungeon.Core.ObserveMonstersOnTheirWay().Count > 0; second++)
            {
                Assert.That(second, Is.LessThan(30));
                Play(bench, 1000); Play(twin, 1000);
                var cells = Stand(bench).SelectMany(pair => pair.Value.Cells).ToArray();
                Assert.That(cells.Distinct().Count(), Is.EqualTo(cells.Length));
                twin.AssertSameExecution(bench);
                bench.Save();
            }
            foreach (var pair in Stand(bench)) Assert.That(pair.Value.Cells, Is.EqualTo(bench.Dungeon.Footprints[pair.Key]));
        }

        // The same visit twice. In one of them the player takes the floor apart around the party: it still walks, fights and
        // leaves on the floor that it entered, and its monsters are the real ones.
        [Test, Timeout(840000)]
        public void H1FineAPartyKeepsItsFloorWhileRoomsAreRebuilt()
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 1000);
            string room = FirstRoom(bench), added = SecondRoom(bench, out var build);
            Build(bench, build.Steps);
            Spend(bench, 900);
            Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Goblin, 4, 14), Purchase(added, MonsterCategory, Skeleton, 5, 20),
                Purchase(added, LootCategory, Cache, 0, 12)));
            Spend(bench, 900);
            string goblin = At(bench, bench.First, 4, 14), skeleton = At(bench, bench.First, 5, 20);
            string[] owned = Owned(bench);
            bench.Save();
            var plain = bench.Twin();
            Assert.That(bench.Admit() && plain.Admit(), Is.True);
            int run = RunOf(OnlyParty(bench)), rebuilt = 0, floors = 0;
            for (int seconds = 0; ; seconds++)
            {
                Assert.That(seconds, Is.LessThan(600), Situation(Party(bench, run)));
                bench.Observe(); plain.Observe();
                Assert.That(Inside(plain, run), Is.EqualTo(Inside(bench, run)));
                if (!Inside(bench, run)) break;
                object here = Party(bench, run), there = Party(plain, run);
                Assert.That(MotionOf(here).CanonicalProjection(), Is.EqualTo(MotionOf(there).CanonicalProjection()), "Every step, second " + seconds);
                floors = Math.Max(floors, PartyField<int>(here, "FloorOrdinal"));
                if (seconds == 3) // The room before the party goes, with the monster and the loot in it.
                {
                    build = new Builder(bench);
                    build.Remove(added); build.ExitBehind(room, 0, 5);
                    Build(bench, build.Steps); rebuilt++;
                    var view = bench.Dungeon.Core.ObserveOccupiedFloors()[bench.First];
                    Assert.That(view.ChangedSince, Is.True);
                    // The view shows the floor as the party has it, also after the dungeon was opened again.
                    foreach (var shown in new[] { view.AsEntered(), bench.Twin().Dungeon.Core.ObserveOccupiedFloors()[bench.First].AsEntered() })
                    {
                        Assert.That(shown.Floor.Layout.Rooms.Select(item => item.RoomInstanceId), Is.EquivalentTo(new[] { room, added }));
                        Assert.That(shown.Footprints.Keys, Is.EquivalentTo(shown.Floor.RoomContents.Assignments.Select(item => item.AssignmentId)));
                        Assert.That(shown.Footprints[skeleton].Min(cell => cell.X), Is.EqualTo(plain.Dungeon.Footprints[skeleton].Min(cell => cell.X)));
                    }
                    Spend(bench, 900);
                }
                if (seconds == 6) // And the room below, before the party comes down.
                {
                    build = new Builder(bench, bench.Second);
                    string below = build.Now.Layout.Rooms.Single().RoomInstanceId;
                    build.Cut(below, "exit");
                    string next = build.Place(Basic, 9, 6); build.Connect(below, next); build.ExitBehind(next, 11, 11);
                    Build(bench, build.Steps); rebuilt++;
                    Spend(bench, 900);
                }
                if (seconds == 9) // The room in which the party is.
                {
                    build = new Builder(bench);
                    string other = build.Place(Basic, 8, 6);
                    build.Remove(room);
                    build.Connect("entrance", other); build.ExitBehind(other, 8, 10);
                    Build(bench, build.Steps); rebuilt++;
                }
            }
            TestContext.WriteLine($"rebuilt {rebuilt} times, deepest floor {floors}");
            Assert.That(rebuilt, Is.EqualTo(3));
            // What the screens tell about the visit: why the party went on or left, and what it earned.
            RunOutcomeRecord Told(OccupiedRootBench of) => of.Dungeon.Core.DescribeNativeVisits(of.Dungeon.Core.CaptureNativeRuntime()).runHistory.LatestOutcome;
            var told = Told(plain);
            Assert.That(told.FloorTransitions.Length, Is.EqualTo(floors + 1).Or.EqualTo(floors), told.ReasonKey);
            foreach (var decision in told.FloorTransitions) { TestContext.WriteLine(decision.Reason); AssertPlayerText(decision.Reason); }
            // The mana is still known after the dungeon was opened again. The reason is not, as in the current game.
            Assert.That(told.ActiveMana, Is.Not.Null);
            Assert.That(JsonUtility.ToJson(Told(bench).ActiveMana), Is.EqualTo(JsonUtility.ToJson(told.ActiveMana)));
            string Outcome(OccupiedRootBench of) => JsonUtility.ToJson(OccupiedRootBench.RuntimeOf(of.Dungeon.Core).runHistory.RecentOutcomes
                .Single(item => item.RunId == Gameplay.RunSimulation.RunSimulationService.RunId(run)));
            TestContext.WriteLine(Outcome(bench));
            Assert.That(Outcome(bench), Is.EqualTo(Outcome(plain)));
            Assert.That(Owned(bench), Is.EqualTo(owned));
            foreach (string monster in new[] { goblin, skeleton })
                Assert.That(bench.Dungeon.Placements.Single(item => item.AssignmentId == monster).InCustody, Is.True);
            // The next party visits the new floor.
            string only = FloorNow(bench).Layout.Rooms.Single().RoomInstanceId;
            Change(bench, Back(bench, bench.First, goblin, only, 10, 17), BuyItems(bench, bench.First, Purchase(only, LootCategory, Cache, 0, 0)));
            for (int seconds = 0; !bench.Admit(); seconds++) { Assert.That(seconds, Is.LessThan(600)); bench.Observe(); }
            Assert.That(bench.Dungeon.Core.ObserveOccupiedFloors()[bench.First].ChangedSince, Is.False);
            Empty(bench);
        }

        // A player who builds rooms and hallways on both floors at random while visitors come, with contents in between.
        // One dungeon is saved and opened again after every second, the other never. Nothing is lost, doubled or given away.
        [Test, Timeout(840000)]
        public void H1FineRoomsBuiltAtRandomLoseNothing()
        {
            var bench = OccupiedRootBench.Build();
            var twin = bench.Twin();
            var random = new System.Random(23);
            var done = new SortedDictionary<string, int>(StringComparer.Ordinal);
            int built = 0, inside = 0, rooms = 0;
            void Note(string what) => done[what] = done.TryGetValue(what, out int count) ? count + 1 : 1;
            void Both(DungeonDraftCommand[] draft)
            {
                foreach (var one in new[] { bench, twin }) { bool saves = one.Saves; one.Saves = false; Build(one, draft); one.Saves = saves; }
            }
            var kinds = new[] { Basic, Rectangle, Chamber };
            for (int step = 0; step < 150; step++)
            {
                foreach (var one in new[] { bench, twin }) OccupiedRootBench.RuntimeOf(one.Dungeon.Core).structureRuntime.ManaReserve = 900;
                Assert.That(twin.Admit(), Is.EqualTo(bench.Admit()));
                string floor = random.Next(2) == 0 ? bench.First : bench.Second;
                Builder build = null;
                string name = null, refused = "none";
                int kind = random.Next(5);
                // The player looks for a place that works.
                for (int attempt = 0; refused != null && attempt < 60; attempt++)
                {
                    build = new Builder(bench, floor);
                    var order = build.Order().ToList();
                    int x = random.Next(0, 14), y = random.Next(0, 14), at = random.Next(1, order.Count - 1);
                    var turned = random.Next(2) == 0 ? CardinalOrientation.Zero : CardinalOrientation.Ninety;
                    refused = null;
                    void Free(string from, string to)
                    {
                        string hall = build.Edge(from, to).EdgeId;
                        foreach (string item in bench.Dungeon.Placements.Where(item => !item.InCustody && item.EdgeId == hall).Select(item => item.AssignmentId)) build.Return(item);
                        build.CutEdge(hall);
                    }
                    if (kind <= 1 && order.Count < 5)
                    {
                        // The last hallway goes, a room comes behind the last one, and the exit goes where it fits.
                        name = "add";
                        string last = order[order.Count - 2];
                        Free(last, "exit");
                        if (build.TryMove(build.Fixed(FixedSpatialStructureKind.CompletionTerminal), random.Next(0, 14), random.Next(0, 14), CardinalOrientation.Zero) != null) refused = "no place";
                        else if (!build.TryPlace(kinds[random.Next(3)], x, y, turned, out string added)) refused = "no place";
                        else if (!build.TryConnect(last, added) || !build.TryConnect(added, "exit")) refused = "no hallway";
                    }
                    else if (kind == 2 && order.Count > 3)
                    {
                        name = "remove";
                        Free(order[at - 1], order[at]); Free(order[at], order[at + 1]);
                        build.Remove(order[at]);
                        if (order[at + 1] == "exit") refused = build.TryMove(build.Fixed(FixedSpatialStructureKind.CompletionTerminal), x, y, CardinalOrientation.Zero);
                        if (refused == null && !build.TryConnect(order[at - 1], order[at + 1])) refused = "no hallway";
                    }
                    else if (kind == 3)
                    {
                        name = "move room";
                        Free(order[at - 1], order[at]); Free(order[at], order[at + 1]);
                        refused = build.TryMove(order[at], x, y, turned);
                        if (refused == null && order[at + 1] == "exit")
                            refused = build.TryMove(build.Fixed(FixedSpatialStructureKind.CompletionTerminal), random.Next(0, 14), random.Next(0, 14), CardinalOrientation.Zero);
                        if (refused == null && (!build.TryConnect(order[at - 1], order[at]) || !build.TryConnect(order[at], order[at + 1]))) refused = "no hallway";
                    }
                    else
                    {
                        bool front = random.Next(3) == 0;
                        name = front ? "move entrance" : "move exit";
                        string from = front ? "entrance" : order[order.Count - 2], to = front ? order[1] : "exit";
                        Free(from, to);
                        refused = build.TryMove(build.Fixed(front ? FixedSpatialStructureKind.Entrance : FixedSpatialStructureKind.CompletionTerminal), x, y, CardinalOrientation.Zero);
                        if (refused == null && !build.TryConnect(from, to)) refused = "no hallway";
                    }
                    if (refused == null) refused = Blocked(bench, build.Steps);
                }
                Note(name + (refused == null ? string.Empty : " refused: " + refused));
                if (refused == null)
                {
                    string[] owned = Owned(bench);
                    double before = WalletOf(bench), paid = PaidFor(bench);
                    var quote = bench.Dungeon.PreviewDraft(build.Steps, out _).Single().Quote;
                    if (bench.Dungeon.Core.ObserveOccupiedFloors().Count > 0) inside++;
                    Both(build.Steps);
                    built++;
                    rooms = Math.Max(rooms, FloorNow(bench, floor).Layout.Rooms.Length);
                    Assert.That(Owned(bench), Is.EqualTo(owned), name);
                    // The store holds 1000. A refund above that is not credited, as in the current game, and the review says so.
                    Assert.That(WalletOf(bench), Is.EqualTo(Math.Min(1000, before - quote.Cost + quote.Refund)).Within(1e-9), name);
                    Assert.That(quote.CreditedRefund, Is.EqualTo(WalletOf(bench) - (before - quote.Cost)).Within(1e-9), name);
                    Assert.That(quote.Refund, Is.LessThanOrEqualTo(paid * RefundShare + 1e-9), name);
                    Assert.That(PaidFor(bench), Is.LessThanOrEqualTo(paid + quote.Cost + 1e-9), name);
                }
                // Contents: out of storage or bought, into any room or hallway.
                foreach (var one in new[] { bench, twin }) OccupiedRootBench.RuntimeOf(one.Dungeon.Core).structureRuntime.ManaReserve = 900;
                var here = FloorNow(bench, floor).Layout;
                string into = here.Rooms[random.Next(here.Rooms.Length)].RoomInstanceId;
                var stored = bench.Dungeon.Placements.Where(item => item.InCustody).ToArray();
                FineRoomContentIntent change = stored.Length > 0 ? Back(bench, floor, stored[random.Next(stored.Length)].AssignmentId, into, random.Next(0, 18), random.Next(0, 18)) :
                    here.Edges.Any(edge => edge.CorridorTiles.Length > 0) && random.Next(3) == 0 ? BuyItems(bench, floor, InHall(bench, floor,
                        here.Edges.First(edge => edge.CorridorTiles.Length > 0).EdgeId, 0, TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId)) :
                    BuyItems(bench, floor, random.Next(2) == 0 ? Purchase(into, MonsterCategory, Goblin, random.Next(0, 18), random.Next(0, 18)) :
                        Purchase(into, LootCategory, Cache, random.Next(0, 18), random.Next(0, 18)));
                refused = bench.Dungeon.Placements.Count > 14 && stored.Length == 0 ? "enough" : Refused(bench, change);
                Note((stored.Length > 0 ? "out of storage" : "buy") + (refused == null ? string.Empty : " refused: " + refused));
                if (refused == null) Both(new[] { change.Command(1) });
                bench.Observe(); twin.Observe();
                if (step % 15 == 0) bench.AssertSameExecution(twin);
            }
            bench.AssertSameExecution(twin);
            TestContext.WriteLine($"BUILT {built} times, {inside} with visitors inside, up to {rooms} rooms on a floor, visits {bench.Admissions}, largest {bench.Store()}");
            foreach (var pair in done) TestContext.WriteLine($"  {pair.Key}: {pair.Value}");
            Assert.That(built, Is.GreaterThan(25)); Assert.That(inside, Is.GreaterThan(5)); Assert.That(rooms, Is.GreaterThan(2));
        }

        static void Act(OccupiedRootBench bench, FineNativeBootstrap.PlayerActionKind kind)
        {
            var trial = bench.Dungeon.Copy();
            trial.Apply(kind, null, bench.Validated);
            bench.Dungeon = trial; bench.Dungeon.StartVisitors(bench.Validated);
            if (bench.Saves) bench.Save();
        }

        static void Learn(OccupiedRootBench bench, params string[] projects)
        {
            // As in play: research is only possible after a visit, and a visit needs contents.
            Assert.That(bench.Dungeon.Core.HasNativeLayout, Is.True);
            OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).completedResearch.ProjectIds = projects;
            bench.Save();
        }

        // The first layout of the second floor is made with the same building draft: several rooms and hallways, and contents,
        // before it is opened for the first time.
        [Test, Timeout(600000)]
        public void H1FineTheSecondFloorStartsWithSeveralRooms()
        {
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench, 1000);
            Change(bench, BuyItems(bench, bench.First, Purchase(FirstRoom(bench), MonsterCategory, Goblin, 0, 0), Purchase(FirstRoom(bench), LootCategory, Cache, 16, 16)));
            Spend(bench, 1000);
            Act(bench, FineNativeBootstrap.PlayerActionKind.FloorShell);
            Spend(bench, 900);
            var build = new Builder(bench, bench.Second);
            build.Move(build.Fixed(FixedSpatialStructureKind.Entrance), 0, 0);
            string one = build.Place(Basic, 0, 3), two = build.Place(Rectangle, 5, 3), three = build.Place(Chamber, 9, 3);
            Assert.That(Blocked(bench, build.Steps), Is.EqualTo(StructuralEditService.RequiredRouteReason));
            build.Connect("entrance", one, two, three);
            build.ExitBehind(three, 10, 10);
            var steps = build.Then(BuyItems(bench, bench.Second, Purchase(three, LootCategory, Cache, 0, 12), Purchase(two, MonsterCategory, Goblin, 8, 0)));
            Assert.That(Blocked(bench, steps), Is.Null);
            double before = WalletOf(bench);
            Build(bench, steps);
            // Today the first room of a floor costs the same as every other one.
            double rooms = new[] { Basic, Rectangle, Chamber }.Sum(kind => { Assert.That(bench.Inputs.Economy.TryRoom(kind, out double price), Is.True); return price; });
            var investment = bench.Dungeon.Investment.Where(item => item.StructureId.StartsWith(bench.Second, StringComparison.Ordinal)).ToArray();
            TestContext.WriteLine($"SECOND rooms {rooms}, hallways {build.Tiles} tiles, paid {before - WalletOf(bench)}, invested " +
                string.Join(" ", investment.Select(item => item.StructureId.Substring(bench.Second.Length) + "=" + (item.ConstructionMana + item.RenovationMana))));
            Assert.That(before - WalletOf(bench), Is.GreaterThanOrEqualTo(HallPrice * build.Tiles));
            Assert.That(FloorNow(bench, bench.Second).ActivationState, Is.EqualTo(FloorActivationState.Inactive));
            Act(bench, FineNativeBootstrap.PlayerActionKind.FloorActivation);
            Assert.That(FloorNow(bench, bench.Second).Layout.Rooms.Length, Is.EqualTo(3));
            bench.Saves = false;
            int deep = 0;
            for (int second = 0; deep == 0; second++)
            {
                Assert.That(second, Is.LessThan(900));
                Spend(bench, 900);
                bench.Admit(); bench.Observe();
                var latest = OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).runHistory?.LatestOutcome;
                if (latest == null) continue;
                deep = latest.RoomResolutions.Count(item => item.FloorIndex == 1);
                if (deep > 0) TestContext.WriteLine($"below after {second} seconds: {deep} rooms, {latest.ReasonKey}");
            }
            Assert.That(deep, Is.EqualTo(3), "The party came through all three rooms.");
        }

        // Side branches with the research and the prices of today, and L2: the party decides whether it goes in.
        [Test, Timeout(840000)]
        public void H1FineAPartyDecidesWhetherItEntersASideBranch([Values("loot", "trap", "loot and trap")] string what)
        {
            var bench = OccupiedRootBench.Build(single: true);
            string room = FirstRoom(bench);
            Spend(bench, 1000);
            Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Goblin, 0, 0), Purchase(room, LootCategory, Cache, 0, 16)));
            Spend(bench, 900);
            var build = new Builder(bench);
            Assert.That(build.TryBranch(room, 3), Is.Null);
            Assert.That(Blocked(bench, build.Steps), Is.EqualTo(BasicBranchingResearchAuthority.ResearchRequiredReason));
            AssertPlayerText(BasicBranchingResearchAuthority.ResearchRequiredReason);
            Learn(bench, "ac_100", BasicBranchingResearchAuthority.ResearchId);
            build = new Builder(bench);
            Assert.That(build.TryBranch(room, 3), Is.Null);
            double before = WalletOf(bench);
            Build(bench, build.Steps);
            Assert.That(before - WalletOf(bench), Is.EqualTo(3 * HallPrice).Within(1e-9));
            var branch = new Builder(bench).Branch;
            var second = new Builder(bench);
            string another = second.TryBranch(room, 2) ?? Blocked(bench, second.Steps);
            TestContext.WriteLine("a second branch: " + another);
            Assert.That(another, Is.Not.Null, "One for each floor, as today.");
            Spend(bench, 900);
            var items = new List<FineRoomPurchase>();
            if (what != "trap") items.Add(InHall(bench, bench.First, branch.EdgeId, 2, LootCategory, Cache));
            if (what != "loot") items.Add(InHall(bench, bench.First, branch.EdgeId, 1, TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId));
            Change(bench, BuyItems(bench, bench.First, items.ToArray()));
            string[] inBranch = bench.Dungeon.Placements.Where(item => item.Segment.HasValue).Select(item => item.AssignmentId).ToArray();
            string loot = what == "trap" ? null : bench.Dungeon.Placements.Single(item => item.Segment == 2).AssignmentId;

            var twin = bench.Twin();
            int entered = 0, passed = 0, undecided = 0, longest = 0;
            for (int visit = 0; visit < 14; visit++)
            {
                for (int wait = 0; ; wait++)
                {
                    Assert.That(wait, Is.LessThan(300));
                    Spend(bench, 900); OccupiedRootBench.RuntimeOf(twin.Dungeon.Core).structureRuntime.ManaReserve = 900;
                    bool came = bench.Admit();
                    Assert.That(twin.Admit(), Is.EqualTo(came));
                    if (came) break;
                    bench.Observe(); twin.Observe();
                }
                int run = RunOf(OnlyParty(bench)), seconds = 0;
                bool? choice = null; int depth = 0; bool retreat = false; string[] reached = Array.Empty<string>();
                while (Inside(bench, run))
                {
                    var party = Party(bench, run);
                    var visits = PartyField<Dictionary<(int Floor, string Branch, string Actor), (int Depth, bool Returned)>>(party, "BranchVisits");
                    if (visits.TryGetValue((0, branch.OptionalBranchId, ""), out var chosen)) choice = chosen.Depth > 0;
                    depth = Math.Max(depth, visits.Where(item => item.Key.Actor != "").Select(item => item.Value.Depth).DefaultIfEmpty(0).Max());
                    retreat |= PartyField<bool>(party, "RetreatRequired");
                    reached = PartyField<HashSet<string>>(party, "ReachedAssignments").ToArray();
                    bench.Observe(); twin.Observe(); seconds++;
                    Assert.That(seconds, Is.LessThan(240), Situation(party));
                }
                longest = Math.Max(longest, seconds);
                TestContext.WriteLine($"{what} visit {visit}: choice {choice}, depth {depth}, {seconds} s, retreat {retreat}");
                if (choice == null) { undecided++; Assert.That(depth, Is.Zero); }
                else if (choice == false)
                {
                    passed++;
                    Assert.That(depth, Is.Zero, "Nobody goes in.");
                    Assert.That(reached.Intersect(inBranch), Is.Empty);
                }
                else
                {
                    entered++;
                    if (!retreat) Assert.That(depth, Is.EqualTo(3), "Somebody has seen its end.");
                    if (!retreat && loot != null) Assert.That(reached.Contains(loot), Is.True, "The loot in it is taken.");
                }
                if (visit % 5 == 0) bench.AssertSameExecution(twin);
            }
            bench.AssertSameExecution(twin);
            TestContext.WriteLine($"BRANCH {what}: entered {entered}, passed by {passed}, not decided {undecided}, longest visit {longest} s, largest {bench.Store()}");
            Assert.That(entered, Is.GreaterThan(0)); Assert.That(passed, Is.GreaterThan(0));
        }

        // The player removes the side branch while a party is in it, and changes a hallway with a trap.
        [Test, Timeout(600000)]
        public void H1FineASideBranchCanGoWhileAPartyIsInIt()
        {
            var bench = OccupiedRootBench.Build(single: true);
            string room = FirstRoom(bench);
            Spend(bench, 1000);
            Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Goblin, 0, 0), Purchase(room, LootCategory, Cache, 0, 16)));
            Learn(bench, "ac_100", BasicBranchingResearchAuthority.ResearchId);
            Spend(bench, 900);
            var build = new Builder(bench);
            Assert.That(build.TryBranch(room, 4), Is.Null);
            Build(bench, build.Steps);
            string branch = build.Branch.EdgeId;
            Change(bench, BuyItems(bench, bench.First, InHall(bench, bench.First, branch, 3, LootCategory, Cache)));
            Spend(bench, 900);
            string loot = bench.Dungeon.Placements.Single(item => item.Segment == 3).AssignmentId;
            string[] owned = Owned(bench);
            int run = 0;
            for (int second = 0; ; second++)
            {
                Assert.That(second, Is.LessThan(1500), "No party went in.");
                Spend(bench, 900);
                if (bench.Admit()) run = RunOf(OnlyParty(bench));
                bench.Observe();
                if (run > 0 && Inside(bench, run) && PartyField<Dictionary<(int Floor, string Branch, string Actor), (int Depth, bool Returned)>>(Party(bench, run), "BranchVisits")
                    .Any(item => item.Key.Actor != "" && !item.Value.Returned)) break;
            }
            build = new Builder(bench);
            build.Retire(branch);
            Assert.That(Blocked(bench, build.Steps), Is.EqualTo(CorridorRenovationConsequences.UnresolvedReason));
            AssertPlayerText(CorridorRenovationConsequences.UnresolvedReason);
            build.Return(loot);
            double before = WalletOf(bench);
            Build(bench, build.Steps);
            Assert.That(WalletOf(bench) - before, Is.EqualTo(Math.Floor(4 * HallPrice * RefundShare)).Within(1e-9));
            Assert.That(Owned(bench), Is.EqualTo(owned));
            Assert.That(bench.Dungeon.Placements.Single(item => item.AssignmentId == loot).InCustody, Is.True);
            for (int second = 0; Inside(bench, run); second++) { Assert.That(second, Is.LessThan(240), Situation(Party(bench, run))); bench.Observe(); }
            var outcome = OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).runHistory.RecentOutcomes.Single(item => item.RunId == Gameplay.RunSimulation.RunSimulationService.RunId(run));
            Assert.That(outcome.ReasonKey, Is.Not.EqualTo(Gameplay.RunSimulation.RunSimulationService.CouldNotGoOnReasonKey));
            Assert.That(OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).sharedBranchKnowledge.Records, Is.Empty, "Nothing is learned about a branch that is gone.");
        }

        // A ready trap on the closed second floor is changed while a party is still inside (review 3, K1). The change is saved, the
        // party walks on as if nobody waited at the trap, and nothing is lost.
        [Test, Timeout(840000)]
        public void H1FineATrapOnTheClosedFloorChangesWhileAPartyIsInside([Values("moved", "stored", "retired", "room moved")] string what)
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 900);
            string first = FirstRoom(bench), second = bench.Second + ".room.player.0000", spike = MvpDungeonPlacementIds.SpikeTrapOptionId;
            Change(bench, BuyItems(bench, bench.First, Purchase(first, LootCategory, Cache, 16, 16)));
            Change(bench, BuyItems(bench, bench.Second, Purchase(second, TrapCategory, spike, 10, 5)));
            string left = At(bench, bench.Second, 2, 0), right = At(bench, bench.Second, 10, 5);
            int run = 0;
            for (int seconds = 0; run == 0 || !Inside(bench, run) || PartyField<int>(Party(bench, run), "FloorOrdinal") == 0; seconds++)
            {
                Assert.That(seconds, Is.LessThan(1200), "No party went down.");
                Spend(bench, 900);
                if (bench.Admit()) run = RunOf(OnlyParty(bench));
                bench.Observe();
            }
            Assert.That(bench.Dungeon.Core.Ready(left) && bench.Dungeon.Core.Ready(right), Is.True, "Nobody has used the traps yet.");
            Act(bench, FineNativeBootstrap.PlayerActionKind.FloorClosing);
            string[] owned = Owned(bench);
            double mana = WalletOf(bench);
            if (what == "moved") Change(bench, Shift(bench, bench.Second, left, 0, 15), Shift(bench, bench.Second, right, 5, 15));
            if (what == "stored") Change(bench, Store(bench, bench.Second, left, right));
            if (what == "retired") Change(bench, GiveUp(bench, bench.Second, left, spike, 0), GiveUp(bench, bench.Second, right, spike, 0));
            if (what == "room moved")
            {
                var build = new Builder(bench, bench.Second);
                var before = build.Now.Layout.Rooms.Single(item => item.RoomInstanceId == second).Anchor;
                build.Cut("entrance", second); build.Cut(second, "exit");
                Assert.That(Enumerable.Range(0, 14 * 14).Select(index => (X: index % 14, Y: index / 14)).Any(place => (place.X != before.X || place.Y != before.Y) &&
                    build.TryMove(second, place.X, place.Y, CardinalOrientation.Zero) == null && build.TryConnect("entrance", second)), Is.True);
                build.ExitBehind(second, 0, 12);
                Build(bench, build.Steps);
            }
            Assert.That(Owned(bench), Is.EqualTo(what == "retired" ? owned.Except(new[] { left, right }).ToArray() : owned));
            if (what == "moved" || what == "stored") Assert.That(WalletOf(bench), Is.EqualTo(mana));
            var asleep = bench.Twin();
            bool held = false;
            for (int seconds = 0; Inside(bench, run); seconds++)
            {
                Assert.That(seconds, Is.LessThan(600), Situation(Party(bench, run)));
                held |= PartyField<int>(Party(bench, run), "FloorOrdinal") == 1 &&
                    MotionOf(Party(bench, run)).InspectCommitted().Any(body => MotionOf(Party(bench, run)).Held(body.Id));
                bench.Observe(); asleep.Observe();
            }
            Assert.That(held, Is.False, "A trap that is gone holds nobody up.");
            bench.AssertSameExecution(asleep);
            if (what != "retired") Assert.That(bench.Dungeon.Core.Ready(left) && bench.Dungeon.Core.Ready(right), Is.True, "Nobody used them.");
        }

        // Closing the second floor and opening it again (design, 4.5): empty, with a party on it, and with a party on its way down.
        [Test, Timeout(840000)]
        public void H1FineTheSecondFloorClosesAndOpensAgain([Values("empty", "party inside", "party on its way down", "party above")] string when)
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 900);
            string first = FirstRoom(bench), second = bench.Second + ".room.player.0000";
            Change(bench, BuyItems(bench, bench.First, Purchase(first, MonsterCategory, Goblin, 0, 0), Purchase(first, LootCategory, Cache, 16, 16)));
            string below = At(bench, bench.Second, 0, 0);
            long[] Counters(OccupiedRootBench of) => (long[])StateOf(of).GetType().GetField("VacancyEpisodes", TimedAny).GetValue(StateOf(of));
            var plain = bench.Twin();
            int run = 0;
            if (when != "empty")
            {
                // The same visit, once with the floor open all the time. Not every party goes down.
                for (int second_ = 0; ; second_++)
                {
                    Assert.That(second_, Is.LessThan(1200), "No party went down.");
                    Spend(bench, 900); OccupiedRootBench.RuntimeOf(plain.Dungeon.Core).structureRuntime.ManaReserve = 900;
                    bool came = bench.Admit(); Assert.That(plain.Admit(), Is.EqualTo(came));
                    if (came) run = RunOf(OnlyParty(bench));
                    bench.Observe(); plain.Observe();
                    if (run == 0 || !Inside(bench, run)) continue;
                    object here = Party(bench, run);
                    if (when == "party above" && PartyField<int>(here, "FloorOrdinal") == 0) break;
                    if (when == "party inside" && PartyField<int>(here, "FloorOrdinal") == 1) break;
                    if (when == "party on its way down" && here.GetType().GetField("PendingTransition", TimedAny).GetValue(here) != null) break;
                }
            }
            string[] owned = Owned(bench);
            double mana = WalletOf(bench);
            Act(bench, FineNativeBootstrap.PlayerActionKind.FloorClosing);
            Assert.That(FloorNow(bench, bench.Second).ActivationState, Is.EqualTo(FloorActivationState.Inactive));
            Assert.That(FloorNow(bench).ActivationState, Is.EqualTo(FloorActivationState.Active));
            Assert.That(WalletOf(bench), Is.EqualTo(mana), "As today, closing costs nothing and gives nothing.");
            Assert.That(Owned(bench), Is.EqualTo(owned));
            Assert.That(Counters(bench).Length, Is.EqualTo(2), "The counters stay.");
            Assert.That(() => Act(bench, FineNativeBootstrap.PlayerActionKind.FloorClosing), Throws.InstanceOf<InvalidDataException>(), "It is closed.");
            if (when == "party inside") Assert.That(bench.Dungeon.Core.ObserveOccupiedFloors()[bench.Second].ChangedSince, Is.True);
            bool down = false;
            for (int seconds = 0; run > 0 && Inside(bench, run); seconds++)
            {
                Assert.That(seconds, Is.LessThan(600), Situation(Party(bench, run)));
                Assert.That(MotionOf(Party(bench, run)).CanonicalProjection(), Is.EqualTo(MotionOf(Party(plain, run)).CanonicalProjection()), "second " + seconds);
                down |= PartyField<int>(Party(bench, run), "FloorOrdinal") == 1;
                bench.Observe(); plain.Observe();
                Assert.That(Inside(plain, run), Is.EqualTo(Inside(bench, run)));
            }
            if (run > 0)
            {
                string Outcome(OccupiedRootBench of) => JsonUtility.ToJson(OccupiedRootBench.RuntimeOf(of.Dungeon.Core).runHistory.RecentOutcomes
                    .Single(item => item.RunId == Gameplay.RunSimulation.RunSimulationService.RunId(run)));
                Assert.That(Outcome(bench), Is.EqualTo(Outcome(plain)));
                if (when != "party above") Assert.That(down, Is.True);
            }
            // Nothing heals on a closed floor, and nobody visits it. It can still be filled and rebuilt.
            var hurt = bench.Dungeon.Core.NativeContinuity.Records.Single(record => record.AssignmentId == below);
            int health = hurt.Health;
            Spend(bench, 900);
            int visits = 0;
            for (int seconds = 0; visits < 2; seconds++)
            {
                Assert.That(seconds, Is.LessThan(900));
                if (bench.Admit()) visits++;
                bench.Observe();
                foreach (object party in LiveParties(bench.Dungeon.Core)) Assert.That(PartyField<int>(party, "FloorOrdinal"), Is.Zero);
            }
            Assert.That(bench.Dungeon.Core.NativeContinuity.Records.Single(record => record.AssignmentId == below).Health, Is.EqualTo(health));
            Spend(bench, 900);
            Change(bench, BuyItems(bench, bench.Second, Purchase(second, LootCategory, Cache, 12, 12)));
            var build = new Builder(bench, bench.Second);
            build.Cut(second, "exit"); build.ExitBehind(second, 0, 12);
            Assert.That(Blocked(bench, build.Steps), Is.Null);
            Build(bench, build.Steps);
            var asleep = bench.Twin();
            long[] before = Counters(bench).ToArray();
            Act(bench, FineNativeBootstrap.PlayerActionKind.FloorActivation); Act(asleep, FineNativeBootstrap.PlayerActionKind.FloorActivation);
            Assert.That(Counters(bench), Is.EqualTo(before));
            bench.AssertSameExecution(asleep);
            bool again = false;
            for (int seconds = 0; !again; seconds++)
            {
                Assert.That(seconds, Is.LessThan(1200), "No party went down again.");
                Spend(bench, 900); OccupiedRootBench.RuntimeOf(asleep.Dungeon.Core).structureRuntime.ManaReserve = 900;
                Assert.That(asleep.Admit(), Is.EqualTo(bench.Admit()));
                bench.Observe(); asleep.Observe();
                again = LiveParties(bench.Dungeon.Core).Cast<object>().Any(party => PartyField<int>(party, "FloorOrdinal") == 1);
            }
            bench.AssertSameExecution(asleep);
            var record = bench.Dungeon.Core.NativeContinuity.Records.Single(item => item.AssignmentId == below);
            TestContext.WriteLine($"CLOSED {when}: health below {health} while closed, {record.Health} when the next party came");
            Assert.That(record.Health, Is.GreaterThanOrEqualTo(health));
        }

        // FineRootLimitDerivationTests counts 8 KiB for the rooms and hallways of one floor. Since players build floors, this looks
        // for the largest floor that the rules allow, and then plays on it: nothing may pass half of its limit.
        [Test, Timeout(840000)]
        public void H1FineTheFullestFloorFitsWhatTheLimitsCount()
        {
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench, 1000);
            string first = FirstRoom(bench);
            Change(bench, BuyItems(bench, bench.First, Purchase(first, MonsterCategory, Goblin, 0, 0), Purchase(first, LootCategory, Cache, 16, 16)));
            Learn(bench, "ac_100", BasicBranchingResearchAuthority.ResearchId);
            Spend(bench, 1000);
            Act(bench, FineNativeBootstrap.PlayerActionKind.FloorShell);
            Spend(bench, 1000);
            var random = new System.Random(5);
            Builder best = null;
            int size = 0, tried = 0, complete = 0;
            for (var watch = System.Diagnostics.Stopwatch.StartNew(); watch.Elapsed.TotalSeconds < 150; tried++)
            {
                var build = new Builder(bench, bench.Second);
                if (build.TryMove(build.Fixed(FixedSpatialStructureKind.Entrance), random.Next(0, 12), random.Next(0, 13), CardinalOrientation.Zero) != null ||
                    build.TryMove(build.Fixed(FixedSpatialStructureKind.CompletionTerminal), random.Next(0, 13), random.Next(0, 13), CardinalOrientation.Zero) != null) continue;
                var rooms = new List<string>();
                for (int attempt = 0; attempt < 60 && rooms.Count < 5; attempt++)
                {
                    bool small = random.Next(3) > 0;
                    if (build.TryPlace(small ? Rectangle : Basic, random.Next(0, 12), random.Next(0, 12),
                        small && random.Next(2) == 0 ? CardinalOrientation.Ninety : CardinalOrientation.Zero, out string added)) rooms.Add(added);
                }
                string at = "entrance";
                bool whole = rooms.Count > 2;
                foreach (string next in rooms.Append("exit")) { whole = whole && build.TryConnect(at, next); at = next; }
                if (!whole) continue;
                for (int tiles = 6; tiles > 0; tiles--) if (rooms.Any(room => build.TryBranch(room, tiles) == null)) break;
                complete++;
                int now = JsonUtility.ToJson(build.Now).Length;
                if (now <= size || Blocked(bench, build.Steps) != null) continue;
                size = now; best = build;
            }
            Assert.That(best, Is.Not.Null, tried + " tried");
            Build(bench, best.Steps);
            var layout = FloorNow(bench, bench.Second).Layout;
            int Largest(string kind) => bench.Store().Records.Values.Where(item => item.Kind == kind).Max(item => item.Bytes);
            int structure = Largest(FineRecordKind.PrimaryFloor);
            TestContext.WriteLine($"FULLEST tried {tried}, complete {complete}: {layout.Rooms.Length} rooms, {layout.Edges.Length} hallways with " +
                $"{layout.Edges.Sum(edge => edge.CorridorTiles.Length)} tiles, {structure} bytes");
            Assert.That(layout.Rooms.Length, Is.GreaterThan(2));
            Assert.That(structure, Is.LessThanOrEqualTo(8 * 1024), "The floor itself, without contents.");

            // As many things as fit, and visitors on it.
            Act(bench, FineNativeBootstrap.PlayerActionKind.FloorActivation);
            int items = 0;
            foreach (var room in layout.Rooms)
                foreach (var (category, option) in new[] { (MonsterCategory, Goblin), (MonsterCategory, Goblin), (LootCategory, Cache), (LootCategory, Cache), (TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId) })
                {
                    Spend(bench, 1000);
                    for (int attempt = 0; attempt < 40; attempt++)
                    {
                        var buy = BuyItems(bench, bench.Second, Purchase(room.RoomInstanceId, category, option, random.Next(0, 20), random.Next(0, 20)));
                        if (Refused(bench, buy) != null) continue;
                        Change(bench, buy); items++;
                        break;
                    }
                }
            var most = new SortedDictionary<string, double>(StringComparer.Ordinal);
            int below = 0;
            for (int second = 0; second < 240; second++)
            {
                OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).structureRuntime.ManaReserve = 900;
                bench.Admit(); bench.Observe();
                if (bench.Dungeon.Core.ObserveOccupiedFloors().ContainsKey(bench.Second)) below++;
                if (second % 4 != 0) continue;
                foreach (var record in bench.Store().Records.Values)
                {
                    double share = 100.0 * record.Bytes / FineRecordKind.MaximumBytes(record.Kind, bench.Context.FineRootLimits.Store);
                    most[record.Kind] = Math.Max(share, most.TryGetValue(record.Kind, out double had) ? had : 0);
                }
            }
            TestContext.WriteLine($"FULLEST played with {items} things, {below} seconds below: " + string.Join(", ", most.Select(pair => $"{pair.Key} {pair.Value:F1}%")));
            Assert.That(below, Is.GreaterThan(5));
            Assert.That(most.Values.Max(), Is.LessThan(50));
        }

        // Both floors as full as a player can make them, and nothing recovers, as after a night without mana. No visit may leave a larger
        // result than FineLargestVisit calculates, and no record may pass half of its limit. The sizes that this test prints are the
        // measured ones in FineRootLimitDerivationTests.
        [Test, Timeout(1500000)]
        public void H1FineTheLargestVisitResultFitsItsRecord()
        {
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench, 1000);
            string first = FirstRoom(bench);
            Change(bench, BuyItems(bench, bench.First, Purchase(first, MonsterCategory, Goblin, 0, 0), Purchase(first, LootCategory, Cache, 16, 16)));
            Learn(bench, "ac_100", BasicBranchingResearchAuthority.ResearchId);
            Spend(bench, 1000);
            Act(bench, FineNativeBootstrap.PlayerActionKind.FloorShell);
            var random = new System.Random(5);
            int things = 0;
            foreach (string floor in new[] { bench.First, bench.Second })
            {
                Spend(bench, 1000);
                Builder best = null;
                int most = -1;
                int possible = FineLargestVisit.Production.Rooms[floor == bench.First ? 0 : 1];
                for (var watch = System.Diagnostics.Stopwatch.StartNew(); most < possible && watch.Elapsed.TotalSeconds < 180;)
                {
                    var build = new Builder(bench, floor);
                    bool upper = floor == bench.First;
                    if (upper) { build.Cut("entrance", first); build.Cut(first, "exit"); }
                    if (build.TryMove(build.Fixed(FixedSpatialStructureKind.Entrance), random.Next(0, 12), random.Next(0, 13), CardinalOrientation.Zero) != null ||
                        build.TryMove(build.Fixed(FixedSpatialStructureKind.CompletionTerminal), random.Next(0, 13), random.Next(0, 13), CardinalOrientation.Zero) != null) continue;
                    var rooms = new List<string>();
                    if (upper) rooms.Add(first);
                    for (int attempt = 0; attempt < 60 && rooms.Count < 5; attempt++)
                        if (build.TryPlace(Rectangle, random.Next(0, 12), random.Next(0, 12),
                            random.Next(2) == 0 ? CardinalOrientation.Ninety : CardinalOrientation.Zero, out string added)) rooms.Add(added);
                    string at = "entrance";
                    bool whole = rooms.Count > 1;
                    foreach (string next in rooms.Append("exit")) { whole = whole && build.TryConnect(at, next); at = next; }
                    if (!whole || rooms.Count <= most || Blocked(bench, build.Steps) != null) continue;
                    most = rooms.Count; best = build;
                }
                Assert.That(best, Is.Not.Null);
                Build(bench, best.Steps);
                TestContext.WriteLine($"LAYOUT {floor} " + JsonUtility.ToJson(FloorNow(bench, floor).Layout));
                if (floor == bench.Second) Act(bench, FineNativeBootstrap.PlayerActionKind.FloorActivation);
                foreach (var room in FloorNow(bench, floor).Layout.Rooms)
                    foreach (var (category, option) in Enumerable.Repeat((MonsterCategory, Goblin), 3).Concat(Enumerable.Repeat((LootCategory, Cache), 2))
                        .Concat(Enumerable.Repeat((TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId), 2)))
                    {
                        Spend(bench, 1000);
                        for (int attempt = 0; attempt < 60; attempt++)
                        {
                            var buy = BuyItems(bench, floor, Purchase(room.RoomInstanceId, category, option, random.Next(0, 20), random.Next(0, 20)));
                            if (Refused(bench, buy) != null) continue;
                            Change(bench, buy); things++;
                            break;
                        }
                    }
                TestContext.WriteLine($"RESULT floor {floor}: {most} rooms, {things} things so far");
            }
            Assert.That(things, Is.GreaterThan(30));

            // It saves only when it measures. Other tests save every second.
            bench.Saves = false;
            // Longer play for a new measurement: DUNGEON_LIMIT_SECONDS.
            int seconds = int.TryParse(Environment.GetEnvironmentVariable("DUNGEON_LIMIT_SECONDS"), out int asked) ? asked : 300;
            var limits = bench.Context.FineRootLimits.Store;
            var sizes = new SortedDictionary<string, long>(StringComparer.Ordinal);
            void Saw(string what, long value) { if (!sizes.TryGetValue(what, out long had) || value > had) sizes[what] = value; }
            var seen = new HashSet<string>();
            for (int second = 0; second < seconds; second++)
            {
                OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).structureRuntime.ManaReserve = 0;
                bench.Admit(); bench.Observe();
                var history = OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).runHistory;
                foreach (var outcome in history.RecentOutcomes.Where(outcome => seen.Add(outcome.RunId)))
                {
                    string json = SaveJson.Write(outcome);
                    Saw("visit", json.Length);
                    TestContext.WriteLine($"RESULT second {second} {outcome.RunId}: {json.Length} bytes, rooms {outcome.ReachedRoomCount}/{outcome.ConfiguredRoomCount}, " +
                        $"listed {outcome.ConfiguredRoutePlacementEffects?.ContributingOptionIds.Length}/{outcome.ReachedRoutePlacementEffects?.ContributingOptionIds.Length}, {outcome.ReasonKey}");
                    foreach (string text in System.Text.RegularExpressions.Regex.Matches(json, "\"([^\"]*)\"").Cast<System.Text.RegularExpressions.Match>().Select(match => match.Groups[1].Value))
                        if (!text.StartsWith("ui.mvp_placement_effects.explanation.", StringComparison.Ordinal))
                            Assert.That(text.Length, Is.LessThanOrEqualTo(FineLargestVisit.LongestText), text);
                }
                foreach (object party in OccupiedRootBench.ConfirmedExpeditions(bench.Dungeon.Core).Values)
                {
                    var (motion, map, admission, other) = PartySize(bench.Dungeon.Core, party);
                    if (PartyField<object>(party, "Snapshot") == null) { Saw("party.finished", motion + map + admission + other); continue; }
                    Saw("party.motion", motion); Saw("party.map", map); Saw("party.admission", admission); Saw("party.other", other);
                }
                if (second % 5 != 0) continue;
                bench.Save();
                var store = bench.Store();
                Saw("save.closure", store.Bytes);
                foreach (var record in store.Records.Values) Saw(record.Kind, record.Bytes);
                byte[] document = bench.Live.Session.GetCurrentBytes();
                Saw("save.manifest", Convert.FromBase64String(System.Text.RegularExpressions.Regex.Match(System.Text.Encoding.UTF8.GetString(document),
                    "\"Manifest\":\"([A-Za-z0-9+/=]+)\"").Groups[1].Value).Length);
                var (nodes, records, characters) = FineLargestVisit.Count(document);
                var visits = history.RecentOutcomes.Append(history.LatestOutcome).Where(outcome => outcome != null).Select(outcome =>
                    System.Text.Encoding.UTF8.GetBytes(SaveJson.Write(outcome))).Select(bytes => (Bytes: bytes.Length, Count: FineLargestVisit.Count(bytes))).ToArray();
                Saw("document.bytes", document.Length); Saw("document.nodes", nodes); Saw("document.records", records); Saw("document.characters", characters);
                Saw("document.without_visits", document.Length - visits.Sum(visit => visit.Bytes));
                Saw("document.nodes_without_visits", nodes - visits.Sum(visit => visit.Count.Nodes));
                Saw("document.records_without_visits", records - visits.Sum(visit => visit.Count.Records));
                Saw("primary.without_visit", store.Records.Values.Where(record => record.Kind == FineRecordKind.Primary).Max(record => record.Bytes) -
                    (history.LatestOutcome == null ? 0 : SaveJson.Write(history.LatestOutcome).Length));
            }
            TestContext.WriteLine($"RESULT {things} things, {seconds} seconds, {seen.Count} visits\n" + string.Join("\n", sizes.Select(pair => $"SIZE {pair.Key} {pair.Value}")));
            Assert.That(seen.Count, Is.GreaterThan(2));
            Assert.That(sizes["visit"], Is.LessThanOrEqualTo(FineLargestVisit.Production.Json), "The calculation of the largest visit is too small.");
            foreach (string kind in sizes.Keys.Where(key => key.StartsWith("fine.record.", StringComparison.Ordinal)))
                Assert.That(sizes[kind] * 2, Is.LessThanOrEqualTo(FineRecordKind.MaximumBytes(kind, limits)), kind);
            Assert.That(sizes["save.manifest"], Is.InRange(1, limits.ManifestBytes / 2));
            Assert.That(sizes["party.motion"], Is.LessThanOrEqualTo(FineRootLimitDerivationTests.ExpeditionMotionBytes));
            Assert.That(sizes["party.other"], Is.LessThanOrEqualTo(FineRootLimitDerivationTests.ExpeditionOtherBytes));
            Assert.That(sizes["party.finished"], Is.LessThanOrEqualTo(FineRootLimitDerivationTests.FinishedPartyBytes));
            Assert.That(sizes[FineRecordKind.Runtime], Is.LessThanOrEqualTo(FineRootLimitDerivationTests.RuntimeFixedBytes));
            Assert.That(sizes[FineRecordKind.RuntimeFloor], Is.LessThanOrEqualTo(FineRootLimitDerivationTests.RuntimeFloorBytes));
            Assert.That(sizes["document.without_visits"], Is.LessThanOrEqualTo(FineRootLimitDerivationTests.DocumentBytes));
            Assert.That(sizes["document.nodes_without_visits"], Is.LessThanOrEqualTo(FineRootLimitDerivationTests.DocumentNodes));
            Assert.That(sizes["document.records_without_visits"], Is.LessThanOrEqualTo(FineRootLimitDerivationTests.DocumentRecords));
            Assert.That(things, Is.GreaterThanOrEqualTo(FineRootLimitDerivationTests.DocumentThings));
        }

        // The parts of a party's record that the limits count: its movement, its map, what it was given on arrival, and the rest.
        static (int Motion, int Map, int Admission, int Other) PartySize(FineDetachedForeground core, object party)
        {
            byte[] Written(Action<System.IO.BinaryWriter> write)
            {
                using var stream = new System.IO.MemoryStream();
                using var writer = new System.IO.BinaryWriter(stream);
                write(writer); writer.Flush();
                return stream.ToArray();
            }
            int whole = Written(writer => typeof(FineDetachedForeground).GetMethod("WriteRootExpedition", TimedAny).Invoke(core, new[] { writer, party })).Length;
            int motion = PartyField<FineMotion>(party, "Motion")?.CanonicalProjection().Length ?? 0;
            int admission = PartyField<byte[]>(party, "AdmissionContinuity")?.Length ?? 0;
            // The same party without its map. It is a copy of nothing: the map is put back.
            string[] names = { "Known", "KnownOpenings", "KnownCorpses", "KnownDefenders", "Observations", "Explored", "ExplorationTargets" };
            var fields = names.Select(name => party.GetType().GetField(name, TimedAny)).ToArray();
            var kept = fields.Select(field => field.GetValue(party)).ToArray();
            int bare;
            try
            {
                foreach (var field in fields) field.SetValue(party, Activator.CreateInstance(field.FieldType));
                bare = Written(writer => typeof(FineDetachedForeground).GetMethod("WriteRootExpedition", TimedAny).Invoke(core, new[] { writer, party })).Length;
            }
            finally { for (int i = 0; i < fields.Length; i++) fields[i].SetValue(party, kept[i]); }
            return (motion, whole - bare, admission, bare - motion - admission);
        }

        // Rooms on both floors and something for storage in one draft.
        static FineNativeBootstrap.RunningDungeon BuildOnBothFloors(OccupiedRootBench bench, FineNativeBootstrap.RunningDungeon dungeon)
        {
            bench.Dungeon = dungeon;
            bool saves = bench.Saves; bench.Saves = false;
            // Nothing may reach the disk here: the save that is tested comes afterwards.
            void Fill() => OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).structureRuntime.ManaReserve = 1000;
            Fill();
            string room = FirstRoom(bench);
            Build(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Goblin, 0, 0)).Command(1));
            Fill();
            var build = new Builder(bench);
            build.Cut(room, "exit"); build.Move(build.Fixed(FixedSpatialStructureKind.CompletionTerminal), 0, 10);
            string added = build.Place(Rectangle, 0, 4);
            build.Connect(room, added, "exit");
            build.Remove(room); build.Connect("entrance", added);
            build.Floor = bench.Second;
            string below = build.Now.Layout.Rooms.Single().RoomInstanceId;
            build.Cut(below, "exit");
            string next = build.Place(Basic, 9, 6); build.Connect(below, next); build.ExitBehind(next, 11, 11);
            Assert.That(Blocked(bench, build.Steps), Is.Null);
            Build(bench, build.Steps);
            Assert.That(FloorNow(bench).Layout.Rooms.Single().RoomInstanceId, Is.EqualTo(added));
            Assert.That(FloorNow(bench, bench.Second).Layout.Rooms.Length, Is.EqualTo(2));
            Assert.That(bench.Dungeon.Placements.Any(item => item.InCustody), Is.True);
            bench.Saves = saves;
            return bench.Dungeon;
        }

        [Test, Timeout(300000)]
        public void H1FineOneDraftBuildsOnBothFloors()
        {
            var bench = OccupiedRootBench.Build();
            string[] owned = Owned(bench);
            BuildOnBothFloors(bench, bench.Dungeon);
            bench.Save();
            bench.AssertSameExecution(bench.Twin());
            Assert.That(owned.Except(Owned(bench)), Is.Empty);
        }

        // The same tile, but now it leads from another room: the trap in it has lost its exact place, and the player decides.
        [Test, Timeout(300000)]
        public void H1FineAHallwayThatLeadsElsewhereGivesItsTrapBack()
        {
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench, 1000);
            string room = FirstRoom(bench);
            var hall = new Builder(bench).Edge("entrance", room);
            Change(bench, BuyItems(bench, bench.First, InHall(bench, bench.First, hall.EdgeId, 0, TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId)));
            Spend(bench, 1000);
            string trap = bench.Dungeon.Placements.Single(item => item.EdgeId == hall.EdgeId).AssignmentId;
            // The same hallway, cut and drawn again, is the same place.
            var build = new Builder(bench);
            build.Cut("entrance", room); build.Connect("entrance", room);
            Assert.That(Blocked(bench, build.Steps), Is.Null);
            Build(bench, build.Steps);
            Assert.That(bench.Dungeon.Placements.Single(item => item.AssignmentId == trap).InCustody, Is.False);
            bool found = false;
            for (int x = 0; !found && x < 9; x++)
            {
                build = new Builder(bench);
                build.Cut("entrance", room);
                build.Move(build.Fixed(FixedSpatialStructureKind.Entrance), x < 4 ? 9 : 0, 0);
                found = build.TryPlace(Basic, x, 1, CardinalOrientation.Zero, out string front) && build.TryConnect(front, room) &&
                    build.Edge(front, room).CorridorTiles.SequenceEqual(hall.CorridorTiles) && build.TryConnect("entrance", front);
            }
            Assert.That(found, Is.True);
            Assert.That(Blocked(bench, build.Steps), Is.EqualTo(CorridorRenovationConsequences.UnresolvedReason));
            build.Return(trap);
            Assert.That(Blocked(bench, build.Steps), Is.Null);
            Build(bench, build.Steps);
            Assert.That(bench.Dungeon.Placements.Single(item => item.AssignmentId == trap).InCustody, Is.True);
        }

        // "Reset hallways" clears every hallway of a floor in one step. Rooms and what they hold stay, and the player draws the hallways anew.
        [Test, Timeout(600000)]
        public void H1FineAllHallwaysOfAFloorAreClearedAndDrawnAnew([Values("same way", "other way")] string how)
        {
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench, 1000);
            string room = FirstRoom(bench), added = SecondRoom(bench, out var build);
            Build(bench, build.Steps);
            Spend(bench, 1000);
            string hall = new Builder(bench).Edge(room, added).EdgeId;
            Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Goblin, 7, 8), Purchase(added, LootCategory, Cache, 0, 0)),
                BuyItems(bench, bench.First, InHall(bench, bench.First, hall, 0, TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId)));
            string trap = bench.Dungeon.Placements.Single(item => item.Segment.HasValue).AssignmentId;
            string[] owned = Owned(bench), rooms = FloorNow(bench).Layout.Rooms.Select(item => item.RoomInstanceId).ToArray();
            Assert.That(bench.Admit(), Is.True);
            for (int second = 0; second < 10; second++) bench.Observe();

            Spend(bench, 900);
            build = new Builder(bench);
            build.Reset();
            Assert.That(build.Now.Layout.Edges, Is.Empty);
            Assert.That(Blocked(bench, build.Steps), Is.EqualTo(StructuralEditService.RequiredRouteReason));
            if (how == "same way") build.Connect("entrance", room, added, "exit");
            else { build.Connect("entrance", added, room); build.ExitBehind(room, 6, 11); }
            string reason = Blocked(bench, build.Steps);
            TestContext.WriteLine($"{how}: {reason ?? "ready"}, tiles {build.Tiles}");
            if (how == "other way") Assert.That(reason, Is.EqualTo(CorridorRenovationConsequences.UnresolvedReason));
            if (reason != null) build.Return(trap);
            var quotes = bench.Dungeon.PreviewDraft(build.Steps, out string obstacle).Select(effect => effect.Quote).ToArray();
            Assert.That(obstacle, Is.Null);
            double before = WalletOf(bench);
            Build(bench, build.Steps);
            Assert.That(before - WalletOf(bench), Is.EqualTo(quotes.Sum(quote => quote.Cost - quote.Refund)).Within(1e-9));
            if (reason == null) Assert.That(before - WalletOf(bench), Is.Zero, "The same hallways cost nothing.");
            Assert.That(Owned(bench), Is.EqualTo(owned), "Nothing is lost or doubled.");
            Assert.That(bench.Dungeon.Placements.Single(item => item.AssignmentId == trap).InCustody, Is.EqualTo(reason != null));
            CollectionAssert.AreEquivalent(rooms, FloorNow(bench).Layout.Rooms.Select(item => item.RoomInstanceId));
            bench.Save();
            var twin = bench.Twin();
            bench.AssertSameExecution(twin);
            for (int second = 0; second < 90; second++)
            {
                if (second % 30 == 0) Assert.That(twin.Admit(), Is.EqualTo(bench.Admit()));
                bench.Observe(); twin.Observe();
            }
            bench.AssertSameExecution(twin);
        }

        static StructuralRouteRenovation Door(Builder build, string from, string to, string opening, string there) => new StructuralRouteRenovation {
            Kind = StructuralRouteRenovationKind.Connect, FloorInstanceId = build.Floor,
            SourceNodeId = build.Now.Layout.Nodes.Single(node => node.RoomInstanceId == from).NodeId,
            DestinationNodeId = build.Now.Layout.Nodes.Single(node => node.RoomInstanceId == to).NodeId,
            Connections = new[] { new AuthoredRouteGeometry { SourcePointId = opening, DestinationPointId = there, Passage = Array.Empty<TileCoordinate>() } } };
    }
}
#endif
