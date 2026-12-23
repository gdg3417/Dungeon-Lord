#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Correction A1 of Review 2: no dungeon locks a party in.
    public partial class H1F4RecoveryIntegrationTests
    {
        // Places items as an older preview did, before the open way was checked. Only this reaches such a dungeon now.
        static void PlaceUnchecked(OccupiedRootBench bench, params FineRoomPurchase[] items)
        {
            object state = typeof(FineNativeBootstrap.RunningDungeon).GetField("state", TimedAny).GetValue(bench.Dungeon);
            object Get(object owner, string name) => owner.GetType().GetProperty(name, TimedAny)?.GetValue(owner) ??
                owner.GetType().GetField(name, TimedAny)?.GetValue(owner);
            var core = bench.Dungeon.Core;
            var runtime = core.CaptureNativeRuntime();
            var starter = Get(state, "Starter");
            var edited = FineNativeRoomContent.Apply(runtime.validatedCanonicalSpatialState,
                (StructuralInvestmentRecord[])Get(starter, "Investment"), runtime.corridorContent, core.BranchKnowledge, core.NativeApparatus,
                core.NativeContinuity, bench.Dungeon.Placements, runtime, BuyItems(bench, bench.First, items), bench.Context);
            var serialized = CanonicalSpatialSaveSerializer.SerializeMembers(edited.Spatial, bench.Context.Limits);
            Assert.That(serialized.IsValid, Is.True);
            core.ApplyNativeRoomContent(bench.First, edited);
            object New(string type, params object[] arguments) => typeof(FineNativeBootstrap).GetNestedType(type, TimedAny)
                .GetConstructors(TimedAny).Single().Invoke(arguments);
            state.GetType().GetProperty("Starter", TimedAny).SetValue(state, New("StarterEffect", serialized.Value, edited.Investment));
            state.GetType().GetProperty("Content", TimedAny).SetValue(state, New("PlacedContent", edited.Placements, edited.Footprints));
            bench.Dungeon.StartVisitors(bench.Validated);
        }

        // The door to the exit: two loot nodes leave less than one body of room in it.
        static FineRoomPurchase[] ClosedExit(string room) => new[] {
            Purchase(room, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.BasicLootNodeOptionId, 5, 18),
            Purchase(room, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.BasicLootNodeOptionId, 7, 18) };

        // The door from the entrance: two monsters stand directly behind it.
        static FineRoomPurchase[] ClosedDoor(string room) => new[] {
            Purchase(room, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.SkeletonOptionId, 5, 0),
            Purchase(room, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.SkeletonOptionId, 7, 0) };

        static object Party(OccupiedRootBench bench, int run) =>
            OccupiedRootBench.ConfirmedExpeditions(bench.Dungeon.Core).Values.Cast<object>().SingleOrDefault(party =>
                (int)party.GetType().GetField("Sequence", TimedAny).GetValue(party) == run);

        static bool Inside(OccupiedRootBench bench, int run) => Party(bench, run) is object party && !TimeInitialized(party, "RetiredAt");

        // One admitted party. Returns the seconds until it left, or null when it is still inside at the end.
        static int? VisitLength(OccupiedRootBench bench, int seconds, out int run)
        {
            Assert.That(bench.Admit(), Is.True, "A party is admitted.");
            run = OccupiedRootBench.ConfirmedExpeditions(bench.Dungeon.Core).Values.Cast<object>().Where(party => !TimeInitialized(party, "RetiredAt"))
                .Select(party => (int)party.GetType().GetField("Sequence", TimedAny).GetValue(party)).Single();
            for (int second = 1; second <= seconds; second++)
            {
                bench.Observe();
                if (!Inside(bench, run)) return second;
            }
            return null;
        }

        [Test, Timeout(600000)]
        public void H1FineAClosedExitOrDoorTrapsAPartyForever([Values("exit", "door", "open")] string what)
        {
            var bench = OccupiedRootBench.Build(single: true);
            bench.Saves = false;
            string room = FirstRoom(bench);
            PlaceUnchecked(bench, what == "exit" ? ClosedExit(room) : what == "door" ? ClosedDoor(room) :
                ClosedExit(room).Take(1).Concat(ClosedDoor(room).Take(1)).ToArray());
            int? length = VisitLength(bench, 300, out _);
            TestContext.WriteLine($"VISIT {what} seconds={length?.ToString() ?? "still inside after 300"}");
            if (what == "open") Assert.That(length, Is.Not.Null, "With one of each the party gets through or dies.");
            else Assert.That(length, Is.Null, "The party stands in the dungeon forever.");
        }

        [Test, Timeout(600000)]
        public void H1FineAPlacementThatLocksAdventurersInIsRefused()
        {
            var bench = OccupiedRootBench.Build(single: true);
            string room = FirstRoom(bench);
            string Try(params FineRoomPurchase[][] steps)
            {
                try { bench.Dungeon.PreviewRoomContent(steps.Select(items => BuyItems(bench, bench.First, items)).ToArray()); return null; }
                catch (InvalidDataException refused) { return refused.Message; }
            }
            var exit = ClosedExit(room); var door = ClosedDoor(room);
            Assert.That(Try(exit), Is.EqualTo(FineNativeRoomContent.WayClosedReason), "Both in one change");
            Assert.That(Try(exit.Take(1).ToArray(), exit.Skip(1).ToArray()), Is.EqualTo(FineNativeRoomContent.WayClosedReason), "One after the other");
            Assert.That(Try(door), Is.EqualTo(FineNativeRoomContent.RoomClosedReason));
            Assert.That(Try(exit.Take(1).ToArray(), door.Take(1).ToArray()), Is.Null, "One of each leaves room.");
            // Loot closes the door from the entrance as well.
            Assert.That(Try(new[] { Purchase(room, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.BasicLootNodeOptionId, 5, 0),
                Purchase(room, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.BasicLootNodeOptionId, 7, 0) }), Is.EqualTo(FineNativeRoomContent.WayClosedReason));
            // Traps are walked over and never close a way.
            Assert.That(Try(new[] { Purchase(room, MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId, 5, 18),
                Purchase(room, MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId, 7, 18) }), Is.Null);
            foreach (string reason in new[] { FineNativeRoomContent.WayClosedReason, FineNativeRoomContent.RoomClosedReason }) AssertPlayerText(reason);
        }

        // A dungeon from an earlier preview still opens, and its player can open the way again one item at a time.
        [Test, Timeout(600000)]
        public void H1FineAnOlderSaveWithAClosedWayOpensAndCanBeCleared()
        {
            var bench = OccupiedRootBench.Build(single: true);
            string room = FirstRoom(bench);
            PlaceUnchecked(bench, ClosedExit(room).Concat(ClosedDoor(room)).ToArray());
            bench.Save(); // Writes, opens again and compares.
            Assert.That(bench.Dungeon.Placements.Count, Is.EqualTo(4));
            FineRoomContentIntent Move(FineNativeRoomContent.Placement item, int x, int y) => new FineRoomContentIntent {
                FloorInstanceId = bench.First, PriceIdentity = bench.Acquisition.Identity, Moves = new[] { new FineDraftReposition { FloorInstanceId = bench.First,
                    AssignmentId = item.AssignmentId, Source = At(item.Local.X, item.Local.Y), Destination = At(x, y) } } };
            FineDraftLocation At(int x, int y) => new FineDraftLocation { RoomInstanceId = room, Segment = -1, X = x, Y = y };
            var loot = bench.Dungeon.Placements.Where(item => item.Local.Y == 18).OrderBy(item => item.Local.X).ToArray();
            var monsters = bench.Dungeon.Placements.Where(item => item.Local.Y == 0).OrderBy(item => item.Local.X).ToArray();
            Assert.That(bench.Dungeon.PreviewRoomContent(Move(loot[0], 0, 10)), Has.Length.EqualTo(1), "The door stays closed, the exit opens.");
            Assert.That(bench.Dungeon.PreviewRoomContent(Move(monsters[0], 0, 10), Move(loot[0], 0, 14)), Has.Length.EqualTo(2));
            // Once it is open, closing it again is refused.
            var again = Assert.Throws<InvalidDataException>(() => bench.Dungeon.PreviewRoomContent(Move(loot[1], 14, 14),
                new FineRoomContentIntent { FloorInstanceId = bench.First, PriceIdentity = bench.Acquisition.Identity, Moves = new[] { new FineDraftReposition {
                    FloorInstanceId = bench.First, AssignmentId = loot[1].AssignmentId, Source = At(14, 14), Destination = At(7, 18) } } }));
            Assert.That(again.Message, Is.EqualTo(FineNativeRoomContent.WayClosedReason));
        }
    }
}
#endif
