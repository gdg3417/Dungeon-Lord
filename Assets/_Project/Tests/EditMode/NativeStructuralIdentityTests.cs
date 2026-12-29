#if UNITY_EDITOR
using NUnit.Framework;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public class NativeStructuralIdentityTests
    {
        [Test]
        public void ConstructionAllocation_ReturnsCompleteDeterministicBundle()
        {
            SavedSpatialFloor floor = Floor("compat.floor.00.legacy-room.00");
            Assert.That(NativeStructuralIdentity.TryAllocateConstructionIdentity(State(floor),
                floor.FloorInstanceId, out NativeRoomConstructionIdentity identity,
                out string reason), Is.True, reason);
            Assert.That(identity.RoomInstanceId, Is.EqualTo("compat.floor.00.room.player.0000"));
            Assert.That(identity.RoomNodeId, Is.EqualTo("compat.floor.00.room.player.0000.node"));
            Assert.That(identity.IncomingRequiredEdgeId,
                Is.EqualTo("compat.floor.00.room.player.0000.edge.incoming"));
            Assert.That(identity.TerminalRequiredEdgeId,
                Is.EqualTo("compat.floor.00.room.player.0000.edge.terminal"));
        }

        [TestCase("node", "node")]
        [TestCase("node", "edge")]
        [TestCase("node", "fixed")]
        [TestCase("node", "assignment")]
        [TestCase("node", "room")]
        [TestCase("incoming", "node")]
        [TestCase("incoming", "edge")]
        [TestCase("incoming", "assignment")]
        [TestCase("terminal", "edge")]
        [TestCase("terminal", "fixed")]
        [TestCase("terminal", "assignment")]
        public void ConstructionAllocation_DerivedBundleCollisionFailsClosed(string member, string owner)
        {
            SavedSpatialFloor floor = Floor("compat.floor.00.legacy-room.00");
            string root = "compat.floor.00.room.player.0000";
            string occupied = member == "node" ? root + ".node" : member == "incoming"
                ? root + ".edge.incoming" : root + ".edge.terminal";
            Occupy(floor, owner, occupied);
            Assert.That(NativeStructuralIdentity.TryAllocateConstructionIdentity(State(floor),
                floor.FloorInstanceId, out NativeRoomConstructionIdentity identity,
                out string reason), Is.False);
            Assert.That(identity, Is.Null);
            Assert.That(reason, Is.EqualTo(NativeStructuralIdentity.InvalidIdentityReason));
        }

        [Test]
        public void ConstructionAllocation_DerivedNodeCollisionOnAnotherFloorFailsClosed()
        {
            SavedSpatialFloor target = Floor("compat.floor.00.legacy-room.00");
            SavedSpatialFloor other = Floor("other.floor.legacy-room.00");
            other.FloorInstanceId = "compat.floor.00.room.player.0000.node";
            other.Layout.FloorId = other.FloorInstanceId;
            var state = State(target, other);
            Assert.That(NativeStructuralIdentity.TryAllocateConstructionIdentity(state,
                target.FloorInstanceId, out NativeRoomConstructionIdentity identity,
                out string reason), Is.False);
            Assert.That(identity, Is.Null);
            Assert.That(reason, Is.EqualTo(NativeStructuralIdentity.InvalidIdentityReason));
        }

        [Test]
        public void Allocation_DependsOnlyOnPersistedStructuralRoomIdentities()
        {
            SavedSpatialFloor floor = Floor("compat.floor.00.legacy-room.00");
            Assert.That(NativeStructuralIdentity.TryAllocateRoomId(State(floor), floor.FloorInstanceId, out string initial,
                out string reason), Is.True, reason);
            Assert.That(initial, Is.EqualTo("compat.floor.00.room.player.0000"));

            floor.RoomContents = new FloorRoomContentState
            {
                NextSequence = 9876,
                Assignments = new[]
                {
                    Assignment("monster", "placement.category.monster"),
                    Assignment("trap", "placement.category.trap"),
                    Assignment("loot", "placement.category.loot_node")
                }
            };
            Assert.That(NativeStructuralIdentity.TryAllocateRoomId(State(floor), floor.FloorInstanceId, out string afterContent,
                out reason), Is.True, reason);
            Assert.That(afterContent, Is.EqualTo(initial));
            Assert.That(floor.Layout.Rooms[0].RoomInstanceId,
                Is.EqualTo("compat.floor.00.legacy-room.00"));
        }

        [Test]
        public void Allocation_AdvancesPastExistingNativeOrdinalWithoutUsingArrayPosition()
        {
            SavedSpatialFloor floor = Floor("compat.floor.00.room.player.0007",
                "compat.floor.00.legacy-room.00", "compat.floor.00.room.player.0002");
            Assert.That(NativeStructuralIdentity.TryAllocateRoomId(State(floor), floor.FloorInstanceId, out string allocated,
                out string reason), Is.True, reason);
            Assert.That(allocated, Is.EqualTo("compat.floor.00.room.player.0008"));

            floor.Layout.Rooms = new[] { floor.Layout.Rooms[2], floor.Layout.Rooms[0], floor.Layout.Rooms[1] };
            Assert.That(NativeStructuralIdentity.TryAllocateRoomId(State(floor), floor.FloorInstanceId, out string reordered,
                out reason), Is.True, reason);
            Assert.That(reordered, Is.EqualTo(allocated));
        }

        [TestCase("compat.floor.00.room.player.bad")]
        [TestCase("compat.floor.00.room.player.00000")]
        [TestCase("compat.floor.00.room.player.-001")]
        public void Allocation_MalformedNativeIdentityFailsClosed(string malformed)
        {
            SavedSpatialFloor floor = Floor(malformed);
            Assert.That(NativeStructuralIdentity.TryAllocateRoomId(State(floor), floor.FloorInstanceId, out string allocated,
                out string reason), Is.False);
            Assert.That(allocated, Is.Null);
            Assert.That(reason, Is.EqualTo(NativeStructuralIdentity.InvalidIdentityReason));
        }

        [Test]
        public void Allocation_DuplicateExistingRoomIdentityFailsClosed()
        {
            SavedSpatialFloor floor = Floor("compat.floor.00.legacy-room.00",
                "compat.floor.00.legacy-room.00");
            Assert.That(NativeStructuralIdentity.TryAllocateRoomId(State(floor), floor.FloorInstanceId,
                out string allocated, out string reason), Is.False);
            Assert.That(allocated, Is.Null);
            Assert.That(reason, Is.EqualTo(NativeStructuralIdentity.InvalidIdentityReason));
        }

        [TestCase("node")]
        [TestCase("edge")]
        [TestCase("fixed")]
        [TestCase("assignment")]
        public void Allocation_ProposedIdentityOccupiedByAnotherCanonicalKindFailsClosed(string kind)
        {
            SavedSpatialFloor floor = Floor("compat.floor.00.legacy-room.00");
            string collision = "compat.floor.00.room.player.0000";
            if (kind == "node") floor.Layout.Nodes = new[] { new FloorRouteNode { NodeId = collision } };
            if (kind == "edge") floor.Layout.Edges = new[] { new FloorRouteEdge { EdgeId = collision } };
            if (kind == "fixed") floor.FixedStructures = new[]
                { new SavedFixedSpatialStructure { FixedStructureInstanceId = collision } };
            if (kind == "assignment") floor.RoomContents.Assignments = new[]
                { new RoomContentAssignment { AssignmentId = collision } };
            Assert.That(NativeStructuralIdentity.TryAllocateRoomId(State(floor), floor.FloorInstanceId,
                out string allocated, out string reason), Is.False);
            Assert.That(allocated, Is.Null);
            Assert.That(reason, Is.EqualTo(NativeStructuralIdentity.InvalidIdentityReason));
        }

        [Test]
        public void Allocation_CollisionOnAnotherFloorFailsClosed()
        {
            SavedSpatialFloor target = Floor("compat.floor.00.legacy-room.00");
            SavedSpatialFloor other = Floor("other.floor.legacy-room.00");
            other.FloorInstanceId = "other.floor"; other.Layout.FloorId = "other.floor";
            other.Layout.Nodes = new[] { new FloorRouteNode
                { NodeId = "compat.floor.00.room.player.0000" } };
            var state = State(target, other);
            Assert.That(NativeStructuralIdentity.TryAllocateRoomId(state, target.FloorInstanceId,
                out string allocated, out string reason), Is.False);
            Assert.That(allocated, Is.Null);
            Assert.That(reason, Is.EqualTo(NativeStructuralIdentity.InvalidIdentityReason));
        }

        // Review 5 of PR 292, D1c: a new hallway never takes a name that is in use, and its number comes from exactly one record.
        [TestCase("node")]
        [TestCase("edge")]
        [TestCase("fixed")]
        [TestCase("assignment")]
        [TestCase("room")]
        [TestCase("node on another floor")]
        [TestCase("returned content")]
        public void EdgeAllocation_NameInUseFailsClosed(string owner)
        {
            const string taken = "compat.floor.00.edge.native.00000000";
            SavedSpatialFloor floor = Floor("compat.floor.00.legacy-room.00"), other = Floor("other.floor.legacy-room.00");
            other.FloorInstanceId = "other.floor"; other.Layout.FloorId = "other.floor";
            AssertEdge(State(floor, other), taken, 1);
            if (owner == "node on another floor") Occupy(other, "node", taken); else Occupy(floor, owner, taken);
            DetachedCanonicalSpatialSaveState state = State(floor, other);
            if (owner == "returned content") state.LifecycleAndOwnership.ReturnedContents = new[]
                { new ReturnedStructuralContent { AssignmentId = taken } };
            AssertEdge(state, null, -1);
        }

        [Test]
        public void Allocation_NeedsExactlyOneNumberRecordInItsRange()
        {
            DetachedCanonicalSpatialSaveState state = State(Floor("compat.floor.00.legacy-room.00"));
            FloorStructuralIdentityLifecycle record = state.LifecycleAndOwnership.Floors[0];
            void AssertRoom(bool given) => Assert.That(NativeStructuralIdentity.TryAllocateRoomId(state, "compat.floor.00",
                out _, out _), Is.EqualTo(given));
            foreach (var records in new[] { null, new FloorStructuralIdentityLifecycle[0], new[] { record, record } })
            {
                state.LifecycleAndOwnership.Floors = records;
                AssertEdge(state, null, -1); AssertRoom(false);
            }
            state.LifecycleAndOwnership.Floors = new[] { record };
            AssertEdge(state, "compat.floor.00.edge.native.00000000", 1); AssertRoom(true);
            record.NextNativeEdgeOrdinal = 99999999;
            AssertEdge(state, "compat.floor.00.edge.native.99999999", 100000000);
            foreach (long outside in new[] { -1L, 100000000L })
            { record.NextNativeEdgeOrdinal = outside; AssertEdge(state, null, -1); }
        }

        private static void AssertEdge(DetachedCanonicalSpatialSaveState state, string expected, long next)
        {
            Assert.That(NativeStructuralIdentity.TryAllocateFreshEdgeIdentity(state, "compat.floor.00", out string edge,
                out long nextOrdinal, out string reason), Is.EqualTo(expected != null));
            Assert.That((edge, nextOrdinal, reason), Is.EqualTo((expected, next,
                expected == null ? NativeStructuralIdentity.InvalidIdentityReason : null)));
        }

        private static SavedSpatialFloor Floor(params string[] roomIds)
        {
            var rooms = new RoomSpatialInstance[roomIds.Length];
            for (int index = 0; index < roomIds.Length; index++)
                rooms[index] = new RoomSpatialInstance { RoomInstanceId = roomIds[index],
                    FloorId = "compat.floor.00", RoomDefinitionId = "spatial.room.basic" };
            return new SavedSpatialFloor { FloorInstanceId = "compat.floor.00",
                Layout = new FloorSpatialLayout { FloorId = "compat.floor.00", Rooms = rooms },
                RoomContents = new FloorRoomContentState() };
        }

        private static RoomContentAssignment Assignment(string id, string category) =>
            new RoomContentAssignment { AssignmentId = id, CategoryId = category };

        private static void Occupy(SavedSpatialFloor floor, string owner, string identity)
        {
            if (owner == "node") floor.Layout.Nodes = new[] { new FloorRouteNode { NodeId = identity } };
            if (owner == "edge") floor.Layout.Edges = new[] { new FloorRouteEdge { EdgeId = identity } };
            if (owner == "fixed") floor.FixedStructures = new[]
                { new SavedFixedSpatialStructure { FixedStructureInstanceId = identity } };
            if (owner == "assignment") floor.RoomContents.Assignments = new[]
                { new RoomContentAssignment { AssignmentId = identity } };
            if (owner == "room") floor.Layout.Rooms = new[] { floor.Layout.Rooms[0],
                new RoomSpatialInstance { RoomInstanceId = identity } };
        }

        private static DetachedCanonicalSpatialSaveState State(params SavedSpatialFloor[] floors)
        {
            var state = new DetachedCanonicalSpatialSaveState { Floors = floors,
                LifecycleAndOwnership = NativeStructuralIdentity.CreateInitialLifecycle(floors) };
            Assert.That(CanonicalSpatialSaveContracts.TryCanonicalize(state,
                new CanonicalSpatialSaveWorkloadLimits(256, 256), out state), Is.True);
            return state;
        }
    }
}
#endif
