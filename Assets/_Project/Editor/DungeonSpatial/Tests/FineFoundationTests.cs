#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;
using UnityEngine;

namespace DungeonBuilder.M0.Editor.DungeonSpatial
{
    public sealed class FineFoundationTests
    {
        private static readonly Lazy<FineRetreatPolicy> AuthoredRetreat = new Lazy<FineRetreatPolicy>(() =>
            FineGeometryAuthoring.ReadVerifiedRetreatPolicy(File.ReadAllBytes(FineGeometryAuthoring.InputPath),
                File.ReadAllBytes(FineGeometryAuthoring.OutputPath)));

        private static FineRetreatPolicy RetreatPolicy => AuthoredRetreat.Value;

        [Test]
        public void ProjectionMatchesStructureAndInvertsNonSquareRooms()
        {
            foreach (var dimensions in new[] { (20, 20), (15, 25), (25, 30), (15, 10), (10, 10) })
            foreach (CardinalOrientation heading in Enum.GetValues(typeof(CardinalOrientation)))
            for (int x = 0; x < dimensions.Item1; x++)
            for (int y = 0; y < dimensions.Item2; y++)
            {
                var local = new FineCell(x, y);
                var anchor = new TileCoordinate(-4, -2);
                var world = FineProjection.ToFloor(local, dimensions.Item1, dimensions.Item2, anchor, heading);
                var restored = FineProjection.FromFloor(world, dimensions.Item1, dimensions.Item2, anchor, heading);
                Assert.That(restored, Is.EqualTo(local));
                var coarse = StructuralEditService.TransformConnectionPointOffset(new TileCoordinate(x / 5, y / 5),
                    heading, new RectangularFootprintDefinition(dimensions.Item1 / 5, dimensions.Item2 / 5));
                Assert.That(FineProjection.StructuralTile(world),
                    Is.EqualTo(new TileCoordinate(anchor.X + coarse.X, anchor.Y + coarse.Y)));
            }
        }

        [Test]
        public void AsymmetricMaskRotatesWithoutFillingItsEmptyCorner()
        {
            var mask = new FineMask(new[] { new FineCell(0, 0), new FineCell(1, 0), new FineCell(2, 0),
                new FineCell(0, 1) });
            Assert.That(mask.RotatePlacement(3, 2, CardinalOrientation.Ninety).Offsets,
                Is.EqualTo(new[] { new FineCell(0, 0), new FineCell(0, 1), new FineCell(0, 2), new FineCell(1, 2) }));
        }

        [Test]
        public void InterfacesOpenExactlyTheAcceptedFacesIncludingAtCorners()
        {
            var floor = Floor(new[] { (0, 0, "entrance"), (1, 0, "passage.first"),
                (1, 1, "passage.corner"), (0, 1, "passage.nonconsecutive") },
                new[] { (0, 0, 1, 0), (1, 0, 1, 1), (1, 1, 0, 1) });
            for (int n = 0; n < 5; n++)
            {
                Assert.That(floor.OpenFace(new FineCell(4, n), new FineCell(5, n)), Is.True);
                Assert.That(floor.OpenFace(new FineCell(5 + n, 4), new FineCell(5 + n, 5)), Is.True);
                Assert.That(floor.OpenFace(new FineCell(n, 4), new FineCell(n, 5)), Is.False);
            }
            Assert.That(floor.CanStep(Mask(2), new FineCell(3, 3), 1, 1), Is.False);
        }

        [TestCase(false, false, false)]
        [TestCase(true, false, false)]
        [TestCase(false, true, false)]
        [TestCase(false, true, true)]
        public void AuthoredFloorTwoKeepsFoldedSegmentsAndAdjacentRoomsSeparate(bool useCap, bool straddled, bool rotated)
        {
            const string instance = "floor.fine.fixture";
            var catalog = JsonUtility.FromJson<SpatialContentCatalog>(File.ReadAllText(
                "Assets/_Project/Data/Production/DungeonSpatial/dungeon_spatial_content.json"));
            var definition = catalog.Floors.Single(floor => floor.FloorIndex == 1);
            var floor = new SavedSpatialFloor
            {
                FloorInstanceId = instance, FloorDefinitionId = definition.FloorDefinitionId, FloorIndex = 1,
                ActivationState = FloorActivationState.Active,
                FixedStructures = new[]
                {
                    Fixed("fixed.entrance", definition.EntranceStructureDefinitionId, 1, 0, FixedSpatialStructureKind.Entrance),
                    Fixed("fixed.completion", definition.CompletionStructureDefinitionId, 11, 12, FixedSpatialStructureKind.CompletionTerminal)
                },
                Layout = new FloorSpatialLayout
                {
                    FloorId = instance,
                    Rooms = new[] { Room("room.a", 2, 5), Room("room.b", 6, 5), Room("room.new", 0, 9) },
                    Nodes = new[]
                    {
                        Node("entrance", FloorRouteNodeKind.Entrance),
                        Node("node.a", FloorRouteNodeKind.Room, "room.a"),
                        Node("node.b", FloorRouteNodeKind.Room, "room.b"),
                        Node("node.new", FloorRouteNodeKind.Room, "room.new"),
                        Node("completion", FloorRouteNodeKind.Completion)
                    },
                    Edges = new[]
                    {
                        Edge("edge.entrance", "entrance", "node.a", "route", "south",
                            (2, 2), (3, 2), (3, 3), (3, 4)),
                        Edge("edge.incoming", "node.a", "node.new", "north.2", "east",
                            (4, 9), (5, 9), (6, 9), (6, 10), (5, 10), (4, 10)),
                        Edge("edge.outgoing", "node.new", "node.b", "east.2", "north",
                            (4, 11), (5, 11), (6, 11), (7, 11), (7, 10), (7, 9)),
                        Edge("edge.completion", "node.b", "completion", "north.2", "route",
                            (8, 9), (9, 9), (10, 9), (11, 9), (11, 10), (11, 11))
                    }
                }
            };
            if (useCap || straddled)
            {
                floor.Layout.Rooms = floor.Layout.Rooms.Take(2).ToArray();
                floor.Layout.Nodes = floor.Layout.Nodes.Where(node => node.NodeId != "node.new")
                    .Append(Node("optional.cap", FloorRouteNodeKind.DeadEnd)).ToArray();
                var doorway = Edge("edge.door", "node.a", "node.b", "east", "west");
                doorway.ConnectionKind = FloorRouteConnectionKind.DirectDoorway;
                doorway.CorridorDefinitionId = null;
                var capEdge = Edge("edge.cap", "node.b", "optional.cap", "east", "", (10, 6), (10, 7));
                capEdge.Classification = RouteClassification.Optional;
                capEdge.OptionalBranchId = "branch.cap";
                floor.Layout.Edges = new[] { floor.Layout.Edges[0], doorway, floor.Layout.Edges[3], capEdge };
                if (rotated)
                {
                    var first = floor.Layout.Rooms[0];
                    first.RoomDefinitionId = "spatial.room.rectangle";
                    first.Anchor = new TileCoordinate(1, 5);
                    first.Orientation = CardinalOrientation.Ninety;
                    floor.Layout.Edges[0].AuthoredGeometry.DestinationPointId = "east";
                    doorway.AuthoredGeometry.SourcePointId = "north";
                }
            }
            var fine = new FineFloorProjection(floor, catalog, new SpatialValidationWorkloadLimits(200), Array.Empty<FineCell>());
            if (straddled)
            {
                CheckStationBoundary(fine.Geometry);
                CheckStationDoorwayBypass(fine.Geometry);
                return;
            }
            if (useCap)
            {
                Assert.That(fine.Geometry.OpenFace(new FineCell(29, 32), new FineCell(30, 32)), Is.True);
                Assert.That(fine.Geometry.OpenFace(new FineCell(29, 35), new FineCell(30, 35)), Is.False);
                Assert.Throws<ArgumentException>(() => fine.AtPassage("edge.door", 0, new FineCell(0, 0)));
                var cap = fine.AtPassage("edge.cap", 1, new FineCell(0, 0));
                Assert.That(fine.IsTerminal(cap), Is.True);
                Assert.That(fine.Resolve(cap), Is.EqualTo(new FineCell(50, 35)));
                var trap = fine.AtPassage("edge.cap", 1, new FineCell(3, 0));
                var loot = fine.AtPassage("edge.cap", 1, new FineCell(3, 2));
                var permission = new CorridorTrapPermission(3, 1);
                Assert.That(fine.ValidateCorridorFixtures("edge.cap", permission, new[] {
                    (trap, FineCategory.Trap, Mask(2)), (loot, FineCategory.Loot, Mask(2)) }), Is.True);
                Assert.That(fine.ValidateCorridorFixtures("edge.cap", permission, new[] {
                    (trap, FineCategory.Trap, Mask(2)), (trap, FineCategory.Loot, Mask(2)) }), Is.False);
                Assert.That(fine.ValidateCorridorFixtures("edge.cap", permission, new[] {
                    (fine.AtPassage("edge.cap", 0, new FineCell(0, 0)), FineCategory.Loot, Mask(2)) }), Is.False);
                Assert.That(fine.Geometry.OpenFace(new FineCell(49, 36), new FineCell(50, 36)), Is.False);
                CheckOptionalEgress(fine.Geometry, false);
                CheckOptionalEgress(fine.Geometry, true);
                CheckCompletedExcursion(fine.Geometry);

                floor.Layout.Edges[3].AuthoredGeometry.Passage = new[] { new TileCoordinate(10, 6), new TileCoordinate(11, 6) };
                var replaced = new FineFloorProjection(floor, catalog, new SpatialValidationWorkloadLimits(200),
                    Array.Empty<FineCell>());
                Assert.Throws<ArgumentException>(() => replaced.Resolve(cap));
                return;
            }
            Assert.That(fine.ToPassageCell("edge.incoming", 1, new FineCell(0, 0)), Is.EqualTo(new FineCell(25, 49)));
            Assert.That(fine.Geometry.OpenFace(new FineCell(22, 44), new FineCell(22, 45)), Is.True);
            Assert.That(fine.Geometry.OpenFace(new FineCell(27, 44), new FineCell(27, 45)), Is.False);
            Assert.That(fine.Geometry.OpenFace(new FineCell(27, 49), new FineCell(27, 50)), Is.False);
            Assert.That(fine.Geometry.OpenFace(new FineCell(32, 49), new FineCell(32, 50)), Is.True);
            CheckHiddenWorld(fine.Geometry);
            CheckRegrouping(fine.Geometry);
            CheckContinuation(fine.Geometry);
            CheckThreeSurvivorsBeyondInverseCache(fine.Geometry);
            var withColumn = new FineFloorProjection(floor, catalog, new SpatialValidationWorkloadLimits(200),
                Mask(2).At(new FineCell(10, 29)));
            CheckSurvivorReposition(withColumn.Geometry);

            SavedFixedSpatialStructure Fixed(string id, string def, int x, int y, FixedSpatialStructureKind kind) =>
                new SavedFixedSpatialStructure
                {
                    FixedStructureInstanceId = id, FixedStructureDefinitionId = def, FloorInstanceId = instance,
                    Anchor = new TileCoordinate(x, y), Kind = kind
                };
            RoomSpatialInstance Room(string id, int x, int y) =>
                new RoomSpatialInstance
                {
                    RoomInstanceId = id, RoomDefinitionId = "spatial.room.basic", FloorId = instance,
                    Anchor = new TileCoordinate(x, y)
                };
            FloorRouteNode Node(string id, FloorRouteNodeKind kind, string room = null) =>
                new FloorRouteNode { NodeId = id, Kind = kind, RoomInstanceId = room, FloorId = instance };
            FloorRouteEdge Edge(string id, string start, string end, string source, string destination,
                params (int X, int Y)[] passage) => new FloorRouteEdge
                {
                    EdgeId = id, FloorId = instance, SourceNodeId = start, DestinationNodeId = end,
                    Classification = RouteClassification.Required, OptionalBranchId = string.Empty,
                    CorridorDefinitionId = "spatial.corridor.straight_stone",
                    ConnectionKind = FloorRouteConnectionKind.PhysicalCorridor,
                    AuthoredGeometry = new AuthoredRouteGeometry
                    {
                        SourcePointId = source, DestinationPointId = destination,
                        Passage = passage.Select(item => new TileCoordinate(item.X, item.Y)).ToArray()
                    }
                };
        }

        private static void CheckStationBoundary(FineFloorGeometry floor)
        {
            const string station = "room:room.a";
            var live = Motion(floor, new[] {
                Actor("a", 12, 8),
                new FineMotion.ActorDefinition("d1", new FineCell(15, 34), Mask(2), 5, adventurer: false, station: station),
                new FineMotion.ActorDefinition("d2", new FineCell(17, 34), Mask(2), 5, adventurer: false, station: station)
            });
            var retreat = new FineWithdrawal(floor, live, RetreatPolicy);
            Move("a", 0, 1, 3);
            Move("a", 1, 0, 5);
            Move("a", 0, 1, 19);
            Move("a", 1, 0, 3);
            Move("d1", 0, -1, 9);
            Move("d2", 0, -1, 9);
            Assert.That(live.Position("a"), Is.EqualTo(new FineCell(20, 30)));
            long quiet = live.Now;
            long revision = live.Revision;
            foreach (var (id, x) in new[] { ("d1", 15), ("d2", 17) })
            {
                Assert.That(retreat.StartOrdinary(new FineMotion.Request(id, 0, -1)), Is.EqualTo(FineReturnProgress.Blocked));
                Assert.That(live.Position(id), Is.EqualTo(new FineCell(x, 25)));
                Assert.That(() => Motion(floor, new[] {
                    new FineMotion.ActorDefinition(id, new FineCell(x, 24), Mask(2), 5, adventurer: false, station: station)
                }), Throws.ArgumentException);
            }
            Assert.That(live.Now, Is.EqualTo(quiet));
            Assert.That(live.Revision, Is.EqualTo(revision));
            Assert.That(live.NextDeadline, Is.Null);
            CheckDoorwayTurn(floor, station);

            retreat.Begin();
            int partySteps = 0;
            int yields = 0;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            for (int attempt = 0; attempt < 12000; attempt++)
            {
                long before = live.Now;
                var result = retreat.Continue(41, 4096);
                Assert.That(live.Now, Is.EqualTo(before));
                if (result == FineReturnProgress.Computing) continue;
                if (result == FineReturnProgress.ArrivedAtEntrance)
                {
                    Assert.That(partySteps, Is.Positive);
                    Assert.That(yields, Is.Positive);
                    Assert.That(Mask(2).At(live.Position("a")).All(cell => floor.Region(cell) == floor.EntranceRegion), Is.True);
                    TestContext.WriteLine("station rejection time={0} return time={1} party steps={2} yields={3} expansions={4} states={5} frontier={6} elapsed ms={7}",
                        quiet, live.Now, partySteps, yields, retreat.NavigationExpansions + retreat.CooperationExpansions, retreat.PeakSearchStates,
                        retreat.PeakSearchFrontier, timer.ElapsedMilliseconds);
                    return;
                }
                Assert.That(result, Is.EqualTo(FineReturnProgress.Started));
                if (retreat.Advance().Single().Adventurer) partySteps++;
                else yields++;
                Assert.That(live.Now, Is.GreaterThan(before));
            }
            throw new InvalidOperationException("station-boundary return did not finish");

            void Move(string id, int dx, int dy, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    Assert.That(retreat.StartOrdinary(new FineMotion.Request(id, dx, dy)), Is.EqualTo(FineReturnProgress.Started));
                    retreat.Advance();
                }
            }
        }

        private static void CheckStationDoorwayBypass(FineFloorGeometry floor)
        {
            var live = Motion(floor, new[] { Actor("a", 12, 8),
                new FineMotion.ActorDefinition("d", new FineCell(17, 32), Mask(2), 5,
                    adventurer: false, station: "room:room.a") });
            var retreat = new FineWithdrawal(floor, live, RetreatPolicy);
            Move("a", 0, 1, 3);
            Move("a", 1, 0, 3);
            Move("a", 0, 1, 17);
            Move("a", 1, 0, 5);
            Move("d", 0, -1, 7);
            retreat.Begin();
            int moves = 0;
            for (int slice = 0; slice < 600; slice++)
            {
                var progress = retreat.Continue(43, 4096);
                if (progress == FineReturnProgress.Computing) continue;
                if (progress == FineReturnProgress.ArrivedAtEntrance)
                {
                    Assert.That(live.Position("d"), Is.EqualTo(new FineCell(17, 25)));
                    Assert.That(moves, Is.Positive);
                    TestContext.WriteLine("station doorway bypass: party steps={0} logical us={1}", moves, live.Now);
                    return;
                }
                Assert.That(progress, Is.EqualTo(FineReturnProgress.Started));
                Assert.That(retreat.Advance().Single().Adventurer, Is.True);
                moves++;
            }
            throw new InvalidOperationException("in-station doorway bypass did not finish");

            void Move(string id, int dx, int dy, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    Assert.That(retreat.StartOrdinary(new FineMotion.Request(id, dx, dy)), Is.EqualTo(FineReturnProgress.Started));
                    retreat.Advance();
                }
            }
        }

        private static void CheckDoorwayTurn(FineFloorGeometry floor, string station)
        {
            var origin = new FineCell(28, 32);
            var wide = new FineMask(new[] { new FineCell(0, 0), new FineCell(1, 0) });
            var tall = new FineMask(new[] { new FineCell(0, 0), new FineCell(0, 1) });
            var exposure = new FineMask(wide.Offsets.Union(tall.Offsets));
            var clearance = new FineMask(exposure.Offsets.Concat(new[] { new FineCell(1, 1), new FineCell(2, 0) }));
            var turn = new FineMotion.FineTurn(0, 1, wide, tall, clearance, exposure);
            Assert.That(floor.OpenFace(origin.Offset(1, 0), origin.Offset(2, 0)), Is.True);
            Assert.That(floor.ContainsStationBody(station, wide.At(origin)), Is.True);
            Assert.That(floor.ContainsStationBody(station, tall.At(origin)), Is.True);
            Assert.That(floor.ContainsStationBody(station, clearance.At(origin)), Is.False);

            FineMotion ActorAtDoor(bool adventurer) => Motion(floor, new[] {
                new FineMotion.ActorDefinition("actor", origin, wide, 5, adventurer: adventurer,
                    station: adventurer ? null : station, turns: new[] { turn, turn.Reverse })
            });
            var request = new FineMotion.Request("actor", turn);
            var defender = ActorAtDoor(false);
            Assert.That(defender.Start(new[] { request }), Is.Empty);
            Assert.That(defender.Now, Is.Zero);
            Assert.That(defender.NextDeadline, Is.Null);
            Assert.That(defender.Start(new[] { new FineMotion.Request("actor", -1, 0) }).Length, Is.EqualTo(1));
            defender.CompleteNext();
            Assert.That(defender.Start(new[] { request }).Length, Is.EqualTo(1));
            defender.CompleteNext();
            Assert.That(defender.Now, Is.EqualTo(400000));

            var party = ActorAtDoor(true);
            Assert.That(party.Start(new[] { request }).Length, Is.EqualTo(1));
            Assert.That(party.CompleteNext().Single().Turn, Is.SameAs(turn));
            Assert.That(party.Now, Is.EqualTo(200000));
        }

        private static void CheckSurvivorReposition(FineFloorGeometry floor)
        {
            var roster = new[] { Actor("a", 12, 8), new FineMotion.ActorDefinition("d", new FineCell(15, 25),
                Mask(2), 5, adventurer: false, station: "room:room.a") };
            var live = Motion(floor, roster);
            var retreat = new FineWithdrawal(floor, live, RetreatPolicy);
            for (int y = 9; y <= 11; y++) Move("a", new FineCell(12, y));
            for (int x = 13; x <= 17; x++) Move("a", new FineCell(x, 11));
            for (int y = 12; y <= 27; y++) Move("a", new FineCell(17, y));
            for (int x = 16; x >= 13; x--) Move("a", new FineCell(x, 27));
            foreach (var pose in new[] { new FineCell(13, 26), new FineCell(12, 25), new FineCell(11, 25),
                         new FineCell(12, 26), new FineCell(12, 27) })
                Move("a", pose);
            for (int x = 14; x >= 10; x--) Move("d", new FineCell(x, 25));
            Move("d", new FineCell(10, 26));
            Move("d", new FineCell(10, 27));
            Assert.That(live.Now, Is.EqualTo(8165686));
            // The historical diagonal is blocked while surrendering both defenders'
            // and adventurers' right to move elsewhere would strand the inverse.
            var blockedInverse = FineTranslation.ExposedCells(Mask(2), new FineCell(12, 26), -1, -1);
            Assert.That(blockedInverse.Overlaps(Mask(2).At(live.Position("d"))), Is.True);
            retreat.Begin();
            int moves = 0;
            for (int slice = 0; slice < 1500; slice++)
            {
                var outcome = retreat.Continue(31, 12000);
                if (outcome == FineReturnProgress.ArrivedAtEntrance)
                {
                    Assert.That(moves, Is.GreaterThan(0));
                    Assert.That(retreat.NavigationExpansions + retreat.CooperationExpansions, Is.GreaterThan(0));
                    TestContext.WriteLine("survivor repair moves={0} expansions={1} peak={2} logical={3}",
                        moves, retreat.NavigationExpansions + retreat.CooperationExpansions, retreat.PeakSearchStates, live.Now);
                    return;
                }
                if (outcome == FineReturnProgress.Computing) continue;
                Assert.That(outcome, Is.EqualTo(FineReturnProgress.Started));
                Assert.That(retreat.Advance(), Is.Not.Empty);
                moves++;
            }
            throw new InvalidOperationException("survivor reposition fixture did not return");

            void Move(string id, FineCell target)
            {
                var source = live.Position(id);
                Assert.That(retreat.StartOrdinary(new FineMotion.Request(id, target.X - source.X, target.Y - source.Y)),
                    Is.EqualTo(FineReturnProgress.Started));
                retreat.Advance();
            }
        }

        private static void CheckHiddenWorld(FineFloorGeometry floor)
        {
            var expected = Trace(false);
            Assert.That(Trace(true), Is.EqualTo(expected));
            Assert.That(expected.Count(item => item.Reason == FineProposalDisposition.Occupied), Is.EqualTo(1));
            Assert.That(expected.Last().End, Is.EqualTo(800000));

            List<(string Actor, FineProposalDisposition Reason, long Start, long End)> Trace(bool hidden)
            {
                var actors = new List<FineMotion.ActorDefinition> { Actor("a", 15, 21), Actor("b", 15, 18) };
                if (hidden)
                    actors.Add(new FineMotion.ActorDefinition("occluded", new FineCell(28, 25), Mask(2), 5, adventurer: false, station: "room:room.a"));
                var motion = Motion(floor, actors);
                var withdrawal = new FineWithdrawal(floor, motion, RetreatPolicy);
                var trace = new List<(string, FineProposalDisposition, long, long)>();
                foreach (string id in new[] { "a", "b", "b", "b", "a" })
                {
                    long start = motion.Now;
                    if (withdrawal.StartOrdinary(new FineMotion.Request(id, 0, 1)) == FineReturnProgress.Started)
                        withdrawal.Advance();
                    trace.Add((id, motion.LastProposal(id), start, motion.Now));
                }
                return trace;
            }
        }

        private static void CheckOptionalEgress(FineFloorGeometry floor, bool entranceKnown)
        {
            var trap = new FineTrapTrigger("branch.trap", "branch.segment.1", 0, new[] { new FineCell(52, 36) }, 0, 0, 0, -1);
            var contacts = new FineTrapContacts(new[] { trap }, 1000000, .5, _ => true);
            var live = new FineMotion(floor, new[] { Actor("a", 48, 31), Actor("b", 45, 31) }, 1000000, 1414214, 125, contacts);
            var retreat = new FineWithdrawal(floor, live, RetreatPolicy);
            for (int i = 0; i < 3; i++) Move("a", 1, 0);
            Move("b", 1, 0);
            for (int i = 0; i < 4; i++) Move("a", 0, 1);
            Assert.That(live.Held("a"), Is.True);
            if (entranceKnown)
                foreach (var (from, to) in new[] {
                    (new FineCell(12, 9), new FineCell(12, 10)), (new FineCell(14, 12), new FineCell(15, 12)),
                    (new FineCell(17, 14), new FineCell(17, 15)), (new FineCell(17, 19), new FineCell(17, 20)),
                    (new FineCell(17, 24), new FineCell(17, 25)), (new FineCell(29, 32), new FineCell(30, 32))
                }) retreat.ObserveKnownConnection(from, to);
            retreat.Begin();
            for (int i = 0; i < 12000; i++)
            {
                var result = retreat.Continue(17);
                if (result == FineReturnProgress.Computing) continue;
                if (result == (entranceKnown ? FineReturnProgress.ArrivedAtEntrance : FineReturnProgress.IncompleteEvidence))
                {
                    Assert.That(live.TrapOutcomes.First().Reason, Is.EqualTo(FineTrapResolution.Activated));
                    Assert.That(live.TrapOutcomes.Count(outcome => outcome.Reason == FineTrapResolution.Activated), Is.EqualTo(1));
                    if (entranceKnown)
                        Assert.That(live.InspectQuiet().All(actor => actor.Mask.At(actor.Anchor)
                            .All(cell => floor.Region(cell) == floor.EntranceRegion)), Is.True);
                    else
                    {
                        Assert.That(Mask(2).At(live.Position("a")).All(cell => floor.Region(cell) == "room:room.b"), Is.True);
                        Assert.That(live.Position("b"), Is.EqualTo(new FineCell(46, 31)));
                    }
                    return;
                }
                Assert.That(result, Is.EqualTo(FineReturnProgress.Started).Or.EqualTo(FineReturnProgress.EventsPending));
                retreat.Advance();
            }
            Assert.Fail("optional branch egress did not finish");

            void Move(string actor, int dx, int dy)
            {
                Assert.That(retreat.StartOrdinary(new FineMotion.Request(actor, dx, dy)), Is.EqualTo(FineReturnProgress.Started));
                Assert.That(retreat.Advance().Length, Is.EqualTo(1));
            }
        }

        private static void CheckCompletedExcursion(FineFloorGeometry floor)
        {
            var live = Motion(floor, new[] { Actor("a", 48, 31) });
            var retreat = new FineWithdrawal(floor, live, RetreatPolicy);
            var prefix = Enumerable.Repeat((1, 0), 3).Concat(Enumerable.Repeat((0, 1), 4)).ToArray();
            foreach (var (dx, dy) in prefix.Concat(prefix.Reverse().Select(step => (-step.Item1, -step.Item2))))
            {
                Assert.That(retreat.StartOrdinary(new FineMotion.Request("a", dx, dy)), Is.EqualTo(FineReturnProgress.Started));
                retreat.Advance();
            }
            Assert.That(retreat.RouteFacts, Is.GreaterThan(1), "completed visit supplies knowledge without permission to re-enter");
            long now = live.Now;
            retreat.Begin();
            for (int i = 0; i < 16; i++)
            {
                var outcome = retreat.Continue(1);
                Assert.That(outcome, Is.EqualTo(FineReturnProgress.Computing).Or.EqualTo(FineReturnProgress.IncompleteEvidence));
                if (outcome == FineReturnProgress.IncompleteEvidence) break;
            }
            Assert.That(live.Now, Is.EqualTo(now));
            Assert.That(live.Position("a"), Is.EqualTo(new FineCell(48, 31)));
            Assert.That(retreat.Continue(1), Is.EqualTo(FineReturnProgress.IncompleteEvidence));
        }

        private static void CheckContinuation(FineFloorGeometry floor)
        {
            var narrow = Replay(1, true);
            Assert.That(Replay(113, false), Is.EqualTo(narrow));

            List<(FineCell, long)> Replay(int slice, bool exerciseStorageLimit)
            {
                var live = Motion(floor, new[] { Actor("a", 12, 8) });
                var retreat = new FineWithdrawal(floor, live, RetreatPolicy);
                Repeat(0, 1, 3);
                Repeat(1, 0, 5);
                Repeat(0, 1, 16);
                Repeat(1, 0, 10);
                for (int lane = 0; lane < 4; lane++)
                {
                    Repeat(0, 1, 1);
                    Repeat(lane % 2 == 0 ? -1 : 1, 0, 16);
                }
                Assert.That(live.CompletedTransitions, Is.EqualTo(102));

                retreat.Begin();
                int capacity = exerciseStorageLimit ? 1 : 1024;
                bool storage = false;
                var trace = new List<(FineCell, long)>();
                for (int i = 0; i < 20000; i++)
                {
                    long before = live.Now;
                    var outcome = retreat.Continue(slice, capacity);
                    Assert.That(live.Now, Is.EqualTo(before), "separate proof work from elapsed time");
                    if (outcome == FineReturnProgress.ArrivedAtEntrance)
                    {
                        Assert.That(Mask(2).At(live.Position("a")).All(cell => floor.Region(cell) == floor.EntranceRegion), Is.True);
                        Assert.That(storage, Is.EqualTo(exerciseStorageLimit));
                        TestContext.WriteLine("return-work={0} states={1} frontier={2} facts={3} return-steps={4} retained-steps={5}",
                            retreat.NavigationExpansions, retreat.PeakSearchStates, retreat.PeakSearchFrontier,
                            retreat.RouteFacts, trace.Count, retreat.PeakPlannedSteps);
                        return trace;
                    }
                    if (outcome == FineReturnProgress.StorageExhausted)
                    {
                        Assert.That(exerciseStorageLimit && !storage, Is.True);
                        int expansions = retreat.NavigationExpansions;
                        Assert.That(retreat.Continue(slice, capacity), Is.EqualTo(FineReturnProgress.StorageExhausted));
                        Assert.That(retreat.NavigationExpansions, Is.EqualTo(expansions));
                        Assert.That(live.Now, Is.EqualTo(before));
                        storage = true;
                        capacity = 1024;
                        continue;
                    }
                    if (outcome == FineReturnProgress.Computing) continue;
                    Assert.That(outcome, Is.EqualTo(FineReturnProgress.Started));
                    trace.Add((retreat.Advance().Single().After, live.Now));
                }
                throw new InvalidOperationException("return fixture did not finish");

                void Repeat(int dx, int dy, int steps)
                {
                    for (int i = 0; i < steps; i++)
                    {
                        Assert.That(retreat.StartOrdinary(new FineMotion.Request("a", dx, dy)), Is.EqualTo(FineReturnProgress.Started));
                        Assert.That(retreat.Advance().Length, Is.EqualTo(1));
                    }
                }
            }
        }

        private static void CheckThreeSurvivorsBeyondInverseCache(FineFloorGeometry floor)
        {
            Assert.That(Run(7), Is.EqualTo(Run(149)));

            List<(string, FineCell, long)> Run(int work)
            {
                var live = Motion(floor, new[] { Actor("a", 12, 4), Actor("b", 12, 6), Actor("c", 12, 8) });
                var retreat = new FineWithdrawal(floor, live, RetreatPolicy);
                foreach (var (id, y, end) in new[] { ("c", 8, 35), ("b", 6, 33), ("a", 4, 31) })
                {
                    Move(id, 0, 1, 11 - y);
                    Move(id, 1, 0, 5);
                    Move(id, 0, 1, end - 11);
                }
                Assert.That(live.CompletedTransitions, Is.EqualTo(96));
                Assert.That(live.Now, Is.EqualTo(19200000));

                var timer = System.Diagnostics.Stopwatch.StartNew();
                var trace = new List<(string, FineCell, long)>();
                retreat.Begin();
                for (int slice = 0; slice < 20000; slice++)
                {
                    long time = live.Now;
                    var progress = retreat.Continue(work);
                    Assert.That(live.Now, Is.EqualTo(time));
                    if (progress == FineReturnProgress.Computing) continue;
                    if (progress == FineReturnProgress.EventsPending)
                    {
                        foreach (var arrival in retreat.Advance()) trace.Add((arrival.Id, arrival.After, live.Now));
                        continue;
                    }
                    if (progress == FineReturnProgress.ArrivedAtEntrance)
                    {
                        Assert.That(live.InspectQuiet().All(actor => actor.Mask.At(actor.Anchor)
                            .All(cell => floor.Region(cell) == floor.EntranceRegion)), Is.True);
                        TestContext.WriteLine("three survivors: slice={0} navigation={1} cooperation={2} states={3} frontier={4} steps={5} ms={6}",
                            work, retreat.NavigationExpansions, retreat.CooperationExpansions, retreat.PeakSearchStates,
                            retreat.PeakSearchFrontier, trace.Count, timer.ElapsedMilliseconds);
                        return trace;
                    }
                    Assert.That(progress, Is.EqualTo(FineReturnProgress.Started));
                    foreach (var arrival in retreat.Advance()) trace.Add((arrival.Id, arrival.After, live.Now));
                }
                throw new InvalidOperationException("three-survivor return did not finish");

                void Move(string id, int dx, int dy, int count)
                {
                    for (int i = 0; i < count; i++)
                    {
                        Assert.That(retreat.StartOrdinary(new FineMotion.Request(id, dx, dy)),
                            Is.EqualTo(FineReturnProgress.Started));
                        Assert.That(retreat.Advance().Length, Is.EqualTo(1));
                    }
                }
            }
        }

        private static void CheckRegrouping(FineFloorGeometry floor)
        {
            foreach (int side in new[] { 2, 3 })
            for (int count = 1; count <= 5; count++)
            {
                var entranceStart = new[] { new FineCell(10, 11), new FineCell(15, 12), new FineCell(15, 15),
                    new FineCell(15, 18), new FineCell(15, 21) };
                var entranceEnd = Enumerable.Range(0, 5).Select(index => new FineCell(17 - 3 * index, 0)).ToArray();
                TestPack("fixed:fixed.entrance", entranceStart, entranceEnd, side, count);
                var terminalStart = Enumerable.Range(0, 5).Select(index => new FineCell(55, 57 - 3 * index)).ToArray();
                var terminalEnd = new[] { new FineCell(61, 67), new FineCell(58, 67), new FineCell(55, 67),
                    new FineCell(61, 64), new FineCell(55, 64) };
                TestPack("fixed:fixed.completion", terminalStart, terminalEnd, side, count);
            }

            void TestPack(string zone, FineCell[] starts, FineCell[] ends, int side, int count)
            {
                long allocated = GC.GetAllocatedBytesForCurrentThread();
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                var actors = starts.Take(count).Select((start, index) => Actor("p" + index, start.X, start.Y, side)).ToArray();
                var targets = actors.Select((actor, index) => (actor.Id, Target: ends[index])).ToDictionary(item => item.Id, item => item.Target);
                Assert.That(FineRegrouping.Certify(floor, actors, targets, zone, 5000, out var route, out int expansions),
                    Is.EqualTo(FineAccess.Reachable), zone + " " + side + " " + count);
                var live = Motion(floor, actors);
                foreach (var command in route)
                {
                    Assert.That(live.Start(new[] { command }).Length, Is.EqualTo(1));
                    live.CompleteNext();
                }
                foreach (var actor in actors)
                    Assert.That(live.Position(actor.Id), Is.EqualTo(targets[actor.Id]));
                long elapsed = System.Diagnostics.Stopwatch.GetTimestamp() - started;
                long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
                TestContext.WriteLine("{0} bodies={1}x{1} count={2} expansions={3} steps={4} logical={5} " +
                    "reservationProbes={6} elapsedUs={7} allocated={8}", zone, side, count,
                    expansions, route.Length, live.Now, live.ReservationChecks,
                    elapsed * 1000000 / System.Diagnostics.Stopwatch.Frequency, bytes);
            }
        }

        [Test]
        public void BothDiagonalIntermediatePlacementsMustBeLegal()
        {
            foreach (var block in new[] { new FineCell(2, 0), new FineCell(0, 2) })
            {
                var floor = Floor(new[] { (0, 0, "room") }, blocked: new[] { block });
                Assert.That(floor.Fits(Mask(2), new FineCell(0, 0)), Is.True);
                Assert.That(floor.Fits(Mask(2), new FineCell(1, 1)), Is.True);
                Assert.That(floor.CanStep(Mask(2), new FineCell(0, 0), 1, 1), Is.False);
            }
        }

        [Test]
        public void CategoryCapacityCannotBeBorrowedAndPhysicalAccessDoesNotCrossWalls()
        {
            var budgets = new Dictionary<FineCategory, int>
            {
                [FineCategory.Monster] = 4, [FineCategory.Trap] = 2, [FineCategory.Loot] = 2
            };
            var a = new FineCell(4, 1);
            var b = new FineCell(5, 1);
            var eligible = new HashSet<FineCell> { a, b };
            Assert.That(FinePlacement.ValidateRoom(new[] { (FineCategory.Loot, 3, new[] { b }) }, budgets, eligible),
                Is.EqualTo("fine.placement.category_budget"));
            Assert.That(FinePlacement.ValidateRoom(new[] { (FineCategory.Trap, 1, new[] { a }),
                (FineCategory.Loot, 2, new[] { a }) }, budgets, eligible), Is.EqualTo("fine.placement.overlap"));
            var fixture = new HashSet<FineCell> { b };
            var walls = Floor(new[] { (0, 0, "a"), (1, 0, "b") });
            var door = Floor(new[] { (0, 0, "a"), (1, 0, "b") }, new[] { (0, 0, 1, 0) });
            Assert.That(FinePlacement.HasCardinalAccess(walls, new[] { a }, fixture), Is.False);
            Assert.That(FinePlacement.HasCardinalAccess(door, new[] { a }, fixture), Is.True);
        }

        [Test]
        public void IndependentlyAuthoredMeleeDistancesUseTheSameEligibilityRule()
        {
            var floor = Floor(new[] { (0, 0, "room"), (1, 0, "room") });
            var blockers = new Dictionary<FineCell, int>();
            var attacker = new[] { new FineCell(0, 0) };
            var diagonal = new[] { new FineCell(1, 1) };
            var distant = new[] { new FineCell(3, 0) };
            Assert.That(Eligible(4, diagonal), Is.False);
            Assert.That(Eligible(6, diagonal), Is.True);
            Assert.That(Eligible(6, distant), Is.False);
            Assert.That(Eligible(12, distant), Is.True);
            blockers.Add(new FineCell(1, 0), 24);
            Assert.That(Eligible(12, distant), Is.False);
            Assert.That(FineDelivery.TrySelectPair(floor, new FineAttackProfile(FineDeliveryKind.Projectile, 60, 18, 18),
                attacker, distant, blockers, out _), Is.False);
            blockers[new FineCell(1, 0)] = 14;
            Assert.That(FineDelivery.TrySelectPair(floor, new FineAttackProfile(FineDeliveryKind.Projectile, 60, 18, 18),
                attacker, distant, blockers, out _), Is.True);

            bool Eligible(int range, FineCell[] target) => FineDelivery.TrySelectPair(floor,
                new FineAttackProfile(FineDeliveryKind.Melee, range, 18, 18), attacker, target, blockers, out _);
        }

        [Test]
        public void ConcurrentMotionCommitsTogetherAndResolvesContestedSpaceCanonically()
        {
            var floor = Floor(new[] { (0, 0, "room"), (1, 0, "room"), (2, 0, "room") });
            var initial = new[] { Actor("a", 0, 0), Actor("b", 3, 0), Actor("c", 8, 0) };
            var requests = new[] { new FineMotion.Request("a", 1, 0), new FineMotion.Request("b", -1, 0),
                new FineMotion.Request("c", 1, 1) };
            foreach (var order in new[] { requests, requests.Reverse().ToArray() })
            {
                var motion = Motion(floor, initial.Reverse());
                Assert.That(motion.Start(order), Is.EqualTo(new[] { "a", "c" }));
                Assert.That(motion.Position("a"), Is.EqualTo(new FineCell(0, 0)));
                Assert.That(motion.CompleteNext().Select(value => value.Id), Is.EqualTo(new[] { "a" }));
                Assert.That(motion.Now, Is.EqualTo(200000));
                Assert.That(motion.CompleteNext().Select(value => value.Id), Is.EqualTo(new[] { "c" }));
                Assert.That(motion.Now, Is.EqualTo(282843));
                Assert.That(motion.RejectedRequests, Is.EqualTo(1));
            }
            var disjoint = Motion(floor, initial);
            Assert.That(disjoint.Start(new[] { requests[0], new FineMotion.Request("c", 1, 0) }).Length, Is.EqualTo(2));
            Assert.That(disjoint.CompleteNext().Length, Is.EqualTo(2));
            Assert.That(disjoint.Now, Is.EqualTo(200000));
        }

        [Test]
        public void InterruptedBodyDiesAtCommittedPoseAndCorpseTerrainSlowsOnce()
        {
            var floor = Floor(new[] { (0, 0, "room"), (1, 0, "room") });
            var motion = Motion(floor, new[] { Actor("a", 2, 0), Actor("b", 0, 0) });
            Assert.That(motion.Start(new[] { new FineMotion.Request("a", 1, 0) }).Length, Is.EqualTo(1));
            motion.RemoveDefeated("a");
            Assert.That(motion.HasCorpse(new FineCell(2, 0)), Is.True);
            Assert.That(motion.HasCorpse(new FineCell(4, 0)), Is.False);
            Assert.That(motion.Start(new[] { new FineMotion.Request("b", 1, 0) }).Length, Is.EqualTo(1));
            motion.CompleteNext();
            Assert.That(motion.Now, Is.EqualTo(250000));
        }

        [Test]
        public void LargerBodiesCannotSwapThroughOneAnother()
        {
            var floor = Floor(new[] { (0, 0, "corridor.a"), (1, 0, "corridor.b") }, new[] { (0, 0, 1, 0) });
            var motion = Motion(floor, new[] { Actor("a", 2, 0, 3), Actor("b", 5, 2, 3) });
            Assert.That(motion.Start(new[] { new FineMotion.Request("a", 1, 0),
                new FineMotion.Request("b", -1, 0) }), Is.Empty);
        }

        // The size of a monster stands twice in the data. When the two differ, the export stops.
        [TestCase(3, 2)] [TestCase(2, 3)]
        public void ASizeThatIsWrittenTwiceCannotDisagree(int width, int depth)
        {
            string csv = File.ReadAllText(FineGeometryAuthoring.InputPath, Encoding.UTF8).Replace("\r\n", "\n");
            const string zombie = "combat.profile.monster.zombie";
            foreach (var (from, to) in new[] { (",Actor,2,2,5,24,18,,", $",Actor,{width},{depth},5,24,18,,"), (",Monster,2,2,2,1,0,0,", $",Monster,2,{width},{depth},1,0,0,") })
            {
                StringAssert.Contains(zombie + from, csv);
                Assert.That(Assert.Throws<InvalidDataException>(() => FineGeometryAuthoring.Build(Encoding.UTF8.GetBytes(csv.Replace(zombie + from, zombie + to)))).Message,
                    Is.EqualTo("fine.authoring.body_sizes_disagree"));
            }
        }

        // Two rooms with a wall between them and a doorway of five feet. Every body up to that width walks through, also when
        // it lies across the way, and a wider one stays in its room.
        [TestCase(1, 2, true)] [TestCase(2, 1, true)] [TestCase(3, 3, true)] [TestCase(5, 5, true)]
        [TestCase(5, 6, false)] [TestCase(6, 6, false)]
        public void BodiesOfEverySizeWalkThroughADoorwayOrStayInTheirRoom(int width, int depth, bool passes)
        {
            var floor = Floor(new[] { (0, 0, "room:a"), (1, 0, "room:a"), (0, 1, "room:a"), (1, 1, "room:a"),
                (2, 0, "room:b"), (3, 0, "room:b"), (2, 1, "room:b"), (3, 1, "room:b") }, new[] { (1, 0, 2, 0) });
            var body = new FineMask(from x in Enumerable.Range(0, width) from y in Enumerable.Range(0, depth) select new FineCell(x, y));
            var seen = new HashSet<FineCell> { new FineCell(0, 0) };
            var open = new Queue<FineCell>(seen);
            while (open.Count > 0)
            {
                var at = open.Dequeue();
                foreach (var way in FineWalkGrid.Directions)
                {
                    var next = at.Offset(way.X, way.Y);
                    if (floor.CanStep(body, at, way.X, way.Y) && seen.Add(next)) open.Enqueue(next);
                }
            }
            Assert.That(seen.Any(at => body.At(at).All(cell => floor.Region(cell) == "room:b")), Is.EqualTo(passes));
            Assert.That(seen.SelectMany(at => body.At(at)).All(floor.Walkable), Is.True);
        }

        [Test]
        public void RetreatPolicyAuthoringFailsClosedForUnsupportedIdentityOrVersion()
        {
            byte[] source = File.ReadAllBytes(FineGeometryAuthoring.InputPath);
            byte[] exported = File.ReadAllBytes(FineGeometryAuthoring.OutputPath);
            var policy = FineGeometryAuthoring.ReadVerifiedRetreatPolicy(source, exported);
            Assert.That((policy.Id, policy.Version), Is.EqualTo(("retreat.protected", 1)));
            Assert.That(() => FineRetreatPolicy.Resolve("retreat.protected", 2), Throws.ArgumentException);
            Assert.That(() => FineRetreatPolicy.Resolve("retreat.unknown", 1), Throws.ArgumentException);
            string csv = System.Text.Encoding.UTF8.GetString(source);
            foreach (var value in new[] { "retreat.protected,RetreatPolicy,2", "retreat.unknown,RetreatPolicy,1" })
            {
                var changed = System.Text.Encoding.UTF8.GetBytes(csv.Replace("retreat.protected,RetreatPolicy,1", value));
                Assert.That(() => FineGeometryAuthoring.Build(changed), Throws.TypeOf<InvalidDataException>());
            }
        }

        // Mages and rangers reach as far as in the current game, and see at least as far as they reach. A room tile is 5 feet.
        [TestCase("adventurer.class.mage")]
        [TestCase("adventurer.class.ranger")]
        public void AdventurersReachAsFarAsInTheCurrentGameAndSeeThatFar(string profile)
        {
            string[] Row(string start) => File.ReadAllLines(FineGeometryAuthoring.InputPath).Single(line =>
                line.StartsWith(start, StringComparison.Ordinal) && !line.Contains(",Actor,")).Split(',');
            string combat = File.ReadAllText("Assets/_Project/Resources/actual_level_combat.json");
            var range = System.Text.RegularExpressions.Regex.Match(combat.Substring(combat.IndexOf("\"" + profile + "\"", StringComparison.Ordinal)), "\"Range\": ([0-9]+)");
            int reach = int.Parse(Row(profile + ",")[2]);
            Assert.That(reach, Is.EqualTo(int.Parse(range.Groups[1].Value) * 5 * 4), "In quarter feet.");
            Assert.That(int.Parse(Row("adventurer.sight,")[2]), Is.GreaterThanOrEqualTo(reach));
        }

        // The values of walking monsters: each one missing, twice or not a number above zero is refused with a reason.
        [Test]
        public void WalkingValuesFailClosedWhenOneIsMissingOrInvalid()
        {
            string csv = File.ReadAllText(FineGeometryAuthoring.InputPath).Replace("\r\n", "\n");
            foreach (var (row, values) in new[] { ("placement.option.monster.goblin,Notice,", "60,,,,,,"), ("placement.option.monster.skeleton,Notice,", "60,,,,,,"),
                ("adventurer.sight,Sight,", "80,,,,,,"), ("monster.return,MonsterReturn,", "3,1000,,,,,"), ("party.patience,PartyPatience,", "10000,,,,,,") })
            {
                string line = row + values + "\n";
                Assert.That(csv, Does.Contain(line));
                foreach (string changed in new[] { "", row + ",,,,,,\n", row + "0" + values.Substring(values.IndexOf(',')) + "\n", row + "-1" + values.Substring(values.IndexOf(',')) + "\n",
                    row + "far" + values.Substring(values.IndexOf(',')) + "\n", line + line, "x" + line, line + "x" + line })
                {
                    var refused = Assert.Throws<InvalidDataException>(() => FineGeometryAuthoring.Build(Encoding.UTF8.GetBytes(csv.Replace(line, changed))), row + " as: " + changed);
                    Assert.That(refused.Message, Does.StartWith("fine.authoring."));
                }
            }
        }

        [Test]
        public void CalibrationExportIsRepeatableAndRejectsDuplicateRows()
        {
            byte[] authored = File.ReadAllBytes(FineGeometryAuthoring.InputPath);
            byte[] expected = File.ReadAllBytes(FineGeometryAuthoring.OutputPath);
            Assert.That(FineGeometryAuthoring.Build(authored), Is.EqualTo(expected));
            Assert.That(FineGeometryAuthoring.Build(authored), Is.EqualTo(expected));
            var duplicate = Encoding.UTF8.GetString(authored) + Encoding.UTF8.GetString(authored).Split('\n')[1] + "\n";
            Assert.Throws<InvalidDataException>(() => FineGeometryAuthoring.Build(Encoding.UTF8.GetBytes(duplicate)));
        }

        [Test]
        public void ExportedProfilesKeepIndependentReachAndRejectCrossDeliveryDuplicates()
        {
            const string actor = "adventurer.class.warrior";
            string source = File.ReadAllText(FineGeometryAuthoring.InputPath);
            byte[] expanded = Encoding.UTF8.GetBytes(source +
                actor + ",Melee,4,18,12,reach_short,,,\n" + actor + ",Melee,12,18,12,reach_extended,,,\n");
            byte[] export = FineGeometryAuthoring.Build(expanded);
            Assert.That(FineGeometryAuthoring.ReadVerifiedAttack(expanded, export, actor, "reach_short").ReachQuarterFeet, Is.EqualTo(4));
            Assert.That(FineGeometryAuthoring.ReadVerifiedAttack(expanded, export, actor, "ordinary").ReachQuarterFeet, Is.EqualTo(6));
            Assert.That(FineGeometryAuthoring.ReadVerifiedAttack(expanded, export, actor, "reach_extended").ReachQuarterFeet, Is.EqualTo(12));
            byte[] conflicting = Encoding.UTF8.GetBytes(source + actor + ",Projectile,60,18,12,ordinary,,,\n");
            Assert.Throws<InvalidDataException>(() => FineGeometryAuthoring.Build(conflicting));
        }

        [Test]
        public void RetainedRoomOrientationsFitAuthorizedMaximumCategoryCombinations()
        {
            var rows = FineGeometryAuthoring.ReadVerifiedRows(File.ReadAllBytes(FineGeometryAuthoring.InputPath),
                File.ReadAllBytes(FineGeometryAuthoring.OutputPath));
            var catalog = JsonUtility.FromJson<SpatialContentCatalog>(File.ReadAllText(
                "Assets/_Project/Data/Production/DungeonSpatial/dungeon_spatial_content.json"));
            foreach (var room in catalog.Rooms)
            foreach (var orientation in room.AllowedOrientations)
            {
                var authored = rows.Single(row => row.Id == room.RoomDefinitionId && row.Kind == "Room");
                var budgets = new Dictionary<FineCategory, int> {
                    [FineCategory.Monster] = authored.Values[0], [FineCategory.Trap] = authored.Values[1], [FineCategory.Loot] = authored.Values[2] };
                var content = new List<(FineCategory Category, int Weight, FineCell[] Mask)>();
                Fill(FineCategory.Monster, "placement.option.monster.goblin", 5);
                Fill(FineCategory.Trap, "placement.option.trap.spike", 9);
                Fill(FineCategory.Loot, "placement.option.loot_node.glittering_hoard", 13);
                var eligible = new HashSet<FineCell>(from x in Enumerable.Range(0, room.GrossFootprint.Width * 5)
                    from y in Enumerable.Range(0, room.GrossFootprint.Height * 5) select Project(x, y));
                Assert.That(FinePlacement.ValidateRoom(content, budgets, eligible), Is.Null,
                    room.RoomDefinitionId + " / " + orientation);
                var allButTarget = new HashSet<FineCell>(content.Take(content.Count - 1).SelectMany(item => item.Mask));
                var shape = new FineFloorGeometry(eligible.Select(FineProjection.StructuralTile).Distinct().Select(tile =>
                    new KeyValuePair<TileCoordinate, string>(tile, "room")), Array.Empty<(TileCoordinate, TileCoordinate)>(),
                    Array.Empty<FineCell>());
                // Find an authenticated-sized approach near the room's free wall, independently of rotation.
                var seed = eligible.OrderBy(cell => cell).First(cell => shape.Fits(Mask(2), cell) &&
                    !Mask(2).At(cell).Any(allButTarget.Contains));
                Assert.That(FinePlacement.FindAccess(shape, Mask(2), seed,
                    new HashSet<FineCell>(content.Last().Mask), allButTarget, 1000, eligible), Is.EqualTo(FineAccess.Reachable));

                FineCell Project(int x, int y) => FineProjection.ToFloor(new FineCell(x, y),
                    room.GrossFootprint.Width * 5, room.GrossFootprint.Height * 5, new TileCoordinate(0, 0), orientation);
                void Fill(FineCategory category, string id, int baseY)
                {
                    int[] values = rows.Single(row => row.Id == id && row.Kind == category.ToString()).Values;
                    Assert.That(budgets[category] % values[0], Is.Zero);
                    for (int slot = 0; slot < budgets[category] / values[0]; slot++)
                    {
                        var cells = (from x in Enumerable.Range(1 + slot * 4, values[1])
                            from y in Enumerable.Range(baseY, values[2]) select Project(x, y)).ToArray();
                        content.Add((category, values[0], cells));
                    }
                }
            }
        }

        private static FineMotion.ActorDefinition Actor(string id, int x, int y, int side = 2) =>
            new FineMotion.ActorDefinition(id, new FineCell(x, y), Mask(side), 5);

        private static FineMotion Motion(FineFloorGeometry floor, IEnumerable<FineMotion.ActorDefinition> actors) =>
            new FineMotion(floor, actors, 1000000, 1414214, 125);

        private static FineMask Mask(int side) => new FineMask(from x in Enumerable.Range(0, side)
            from y in Enumerable.Range(0, side) select new FineCell(x, y));

        private static FineFloorGeometry Floor((int X, int Y, string Id)[] regions,
            (int X, int Y, int ToX, int ToY)[] faces = null, FineCell[] blocked = null) =>
            new FineFloorGeometry(regions.Select(r => new KeyValuePair<TileCoordinate, string>(new TileCoordinate(r.X, r.Y), r.Id)),
                (faces ?? Array.Empty<(int, int, int, int)>()).Select(f =>
                    (new TileCoordinate(f.X, f.Y), new TileCoordinate(f.ToX, f.ToY))), blocked ?? Array.Empty<FineCell>());
    }
}
#endif
