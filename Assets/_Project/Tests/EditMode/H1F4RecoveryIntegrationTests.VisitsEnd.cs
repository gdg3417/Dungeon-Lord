#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using UnityEngine;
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
            core.ApplyNativeRoomContent(new[] { bench.First }, edited);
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

        // Where a party stands and what is due for it, for the message of a test that fails.
        static string Situation(object party)
        {
            object Field(string name) => party.GetType().GetField(name, TimedAny).GetValue(party);
            var motion = Field("Motion");
            var bodies = (System.Collections.IEnumerable)motion.GetType().GetMethod("InspectCommitted", TimedAny).Invoke(motion, null);
            var at = bodies.Cast<object>().Select(body => body.GetType().GetField("Anchor", TimedAny)?.GetValue(body) ?? body.GetType().GetProperty("Anchor", TimedAny).GetValue(body))
                .Cast<FineCell>().Select(cell => cell.X + ":" + cell.Y);
            object combat = Field("Combat");
            return $"at {string.Join(" ", at)} explored={((System.Collections.IEnumerable)Field("Explored")).Cast<object>().Count()} known={((System.Collections.IEnumerable)Field("Known")).Cast<object>().Count()}" +
                $" fight={(combat == null ? "none" : combat.GetType().GetProperty("NextRoundAt", TimedAny).GetValue(combat) ?? "waiting")} back={Field("RetreatRequired")} decision={TimeInitialized(party, "DecisionDue")}" +
                $" motion={motion.GetType().GetProperty("NextDeadline", TimedAny)?.GetValue(motion)}";
        }

        static T PartyField<T>(object party, string name) => (T)party.GetType().GetField(name, TimedAny).GetValue(party);

        // What has to hold for a party that could not go on: the visit is over, it is no success, nothing is credited, and the
        // floor is free for the next party and for changes.
        static RunOutcomeRecord AssertLeftWithoutSuccess(OccupiedRootBench bench, int run, string what)
        {
            var runtime = OccupiedRootBench.RuntimeOf(bench.Dungeon.Core);
            var outcome = runtime.runHistory.LatestOutcome;
            TestContext.WriteLine($"OUTCOME {what} {JsonUtility.ToJson(outcome)}");
            Assert.That(outcome.RunId, Is.EqualTo(RunSimulationService.RunId(run)), what);
            Assert.That(PartyField<object>(Party(bench, run), "Combat"), Is.Null, what);
            Assert.That(bench.Dungeon.Core.ObserveOccupiedFloors(), Is.Empty, what + ": the floor is free.");
            Assert.That(bench.Admit(), Is.True, what + ": the next party comes in.");
            return outcome;
        }

        [Test, Timeout(840000)]
        public void H1FineAVisitEndsWhenTheExitOrTheDoorIsClosed([Values("exit", "door", "open")] string what)
        {
            // This bench saves and reopens every second, and its twin never does.
            var bench = OccupiedRootBench.Build(single: true);
            string room = FirstRoom(bench);
            PlaceUnchecked(bench, what == "exit" ? ClosedExit(room) : what == "door" ? ClosedDoor(room) :
                ClosedExit(room).Take(1).Concat(ClosedDoor(room).Take(1)).ToArray());
            bench.Save();
            var twin = bench.Twin();
            int? length = VisitLength(bench, 300, out int run);
            Assert.That(length, Is.Not.Null, "The party leaves the dungeon.");
            Assert.That(VisitLength(twin, 300, out _), Is.EqualTo(length));
            bench.AssertSameExecution(twin);
            TestContext.WriteLine($"VISIT {what} seconds={length}");
            var outcome = OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).runHistory.LatestOutcome;
            if (what != "open") AssertLeftWithoutSuccess(bench, run, what);
            else TestContext.WriteLine("OUTCOME open " + JsonUtility.ToJson(outcome));
            // The way can be opened again between two visits, which is what the player has to do.
            bench.Observe();
        }

        // A fight in which nobody can win ends at the round limit, and the party turns back instead of standing there.
        [Test, Timeout(840000)]
        public void H1FineAVisitEndsWhenAFightReachesItsRoundLimit()
        {
            var bench = OccupiedRootBench.Build(single: true);
            string room = FirstRoom(bench);
            PlaceUnchecked(bench, Purchase(room, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.SkeletonOptionId, 9, 9));
            bench.Save();
            bench.Saves = false;
            Assert.That(bench.Admit(), Is.True);
            object Live() => OccupiedRootBench.ConfirmedExpeditions(bench.Dungeon.Core).Values.Cast<object>().Single(party => !TimeInitialized(party, "RetiredAt"));
            int run = PartyField<int>(Live(), "Sequence");
            for (int second = 0; second < 120 && !PartyField<bool>(Live(), "CombatStalled"); second++)
            {
                // The limit of this fight is its next round. In the game it is the 32nd.
                if (PartyField<object>(Live(), "Combat") is object combat)
                    combat.GetType().GetField("maximumRounds", TimedAny).SetValue(combat, (int)combat.GetType().GetField("rounds", TimedAny).GetValue(combat) + 1);
                bench.Observe();
            }
            Assert.That(PartyField<bool>(Live(), "CombatStalled"), Is.True, "The fight reached its limit.");
            Assert.That(PartyField<bool>(Live(), "RetreatRequired"), Is.True, "The party turns back.");
            bench.Saves = true;
            bench.Save(); // The save holds a party that turned back, and play goes on from it the same way.
            var twin = bench.Twin();
            for (int second = 0; second < 120 && Inside(bench, run); second++) { bench.Observe(); twin.Observe(); }
            Assert.That(Inside(bench, run), Is.False, "The party left.");
            bench.AssertSameExecution(twin);
            AssertLeftWithoutSuccess(bench, run, "round limit");
        }

        // An older save can hold a party that stands still after its fight. It turns back when play goes on.
        [Test, Timeout(840000)]
        public void H1FineAPartyThatStoodStillInAnOlderSaveLeaves()
        {
            var bench = OccupiedRootBench.Build(single: true);
            string room = FirstRoom(bench);
            PlaceUnchecked(bench, Purchase(room, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.SkeletonOptionId, 9, 9));
            bench.Save();
            bench.Saves = false;
            Assert.That(bench.Admit(), Is.True);
            bench.Observe(3);
            object party = OccupiedRootBench.ConfirmedExpeditions(bench.Dungeon.Core).Values.Cast<object>().Single(item => !TimeInitialized(item, "RetiredAt"));
            int run = PartyField<int>(party, "Sequence");
            party.GetType().GetField("Combat", TimedAny).SetValue(party, null);
            party.GetType().GetField("CombatStalled", TimedAny).SetValue(party, true);
            bench.Saves = true;
            bench.Save();
            for (int second = 0; second < 120 && Inside(bench, run); second++) bench.Observe();
            Assert.That(Inside(bench, run), Is.False, "The party left.");
            AssertLeftWithoutSuccess(bench, run, "older save");
        }

        // L12: visitors see the Goblin in the corner, and nobody without a ranged attack can get to it.
        [Test, Timeout(840000)]
        public void H1FineAMonsterThatNobodyCanReachIsPassedWithoutCredit()
        {
            var bench = OccupiedRootBench.Build(single: true);
            string room = FirstRoom(bench);
            bench.Saves = false;
            PlaceUnchecked(bench, Purchase(room, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId, 18, 18),
                Purchase(room, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.BasicLootNodeOptionId, 5, 9));
            string goblin = bench.Dungeon.Placements.Single(item => item.Local.Equals(new FineCell(18, 18))).AssignmentId;
            // Nothing that a player can place does this today, so the test digs a ditch around the corner: it can be looked
            // over and not walked over.
            object ground = ((Array)typeof(FineDetachedForeground).GetField("visits", TimedAny).GetValue(bench.Dungeon.Core)).GetValue(0);
            var geometry = PartyField<FineFloorGeometry>(ground, "Geometry");
            object defender = PartyField<Array>(ground, "Defenders").GetValue(0);
            var corner = PartyField<FineCell>(defender, "Anchor");
            ground.GetType().GetField("Geometry", TimedAny).SetValue(ground, geometry.WithBlocked(Enumerable.Range(-4, 6).SelectMany(at => new[] {
                corner.Offset(-4, at), corner.Offset(-3, at), corner.Offset(at, -4), corner.Offset(at, -3) }).Where(geometry.Contains).Distinct()));
            int passed = 0, fought = 0;
            for (int visit = 0; visit < 60 && passed < 2; visit++)
            {
                for (int second = 0; second < 600 && bench.Dungeon.Core.ObserveOccupiedFloors().Count > 0; second++) bench.Observe();
                if (!bench.Admit()) { bench.Observe(); continue; }
                object Live() => OccupiedRootBench.ConfirmedExpeditions(bench.Dungeon.Core).Values.Cast<object>().SingleOrDefault(party => !TimeInitialized(party, "RetiredAt"));
                object party = Live();
                int run = PartyField<int>(party, "Sequence");
                var roster = PartyField<ActualAdmittedRoster>(party, "Roster");
                string classes = string.Join(",", roster.Members.Select(member => member.ClassId.Replace("adventurer.class.", "")));
                bool met = false, struck = false;
                int length = 0;
                for (; length < 300 && Inside(bench, run); length++)
                {
                    bench.Observe();
                    object combat = Live() == null ? null : PartyField<object>(Live(), "Combat");
                    met |= combat != null;
                    struck |= combat != null && combat.GetType().GetProperty("NextRoundAt", TimedAny).GetValue(combat) != null;
                }
                Assert.That(Inside(bench, run), Is.False, "Visit " + run + " ends: " + classes);
                var outcome = OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).runHistory.LatestOutcome;
                TestContext.WriteLine($"CORNER run={run} {classes} met={met} struck={struck} seconds={length} {JsonUtility.ToJson(outcome)}");
                if (struck) { fought++; continue; }
                if (!met) continue;
                passed++;
                Assert.That(MonsterOf(bench, goblin)?.RevivalRequired, Is.Not.True, "Nobody struck the Goblin.");
            }
            Assert.That(passed, Is.GreaterThan(0), "A party without a ranged attack met the Goblin. Fights: " + fought);
        }

        // No room for the party at the entrance of the next floor: it goes home with what it has.
        [Test, Timeout(840000)]
        public void H1FineAVisitEndsWhenThePartyCannotLandOnTheNextFloor()
        {
            var bench = OccupiedRootBench.Build();
            bench.Saves = false;
            var visits = (Array)typeof(FineDetachedForeground).GetField("visits", TimedAny).GetValue(bench.Dungeon.Core);
            bool blocked = false;
            for (int attempt = 0; attempt < 20 && !blocked; attempt++)
            {
                if (!bench.Admit()) { bench.Observe(); continue; }
                int run = OccupiedRootBench.ConfirmedExpeditions(bench.Dungeon.Core).Values.Cast<object>().Select(party => PartyField<int>(party, "Sequence")).Max();
                for (int second = 0; second < 300 && Inside(bench, run); second++)
                {
                    // Nothing that a player can place gets this far, so the test takes the entrance away.
                    visits = (Array)typeof(FineDetachedForeground).GetField("visits", TimedAny).GetValue(bench.Dungeon.Core);
                    visits.GetValue(1).GetType().GetField("Entrance", TimedAny).SetValue(visits.GetValue(1), Array.Empty<FineCell>());
                    if (PartyField<bool>(Party(bench, run), "LandingBlocked")) blocked = true;
                    bench.Dungeon.Advance(bench.Dungeon.PlayedThrough + 100, bench.Validated);
                }
                Assert.That(Inside(bench, run), Is.False, "The party left.");
                TestContext.WriteLine($"LANDING run={run} seen={blocked} " + JsonUtility.ToJson(OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).runHistory.LatestOutcome));
                if (PartyField<int>(Party(bench, run), "FloorOrdinal") != 0) Assert.Fail("Nobody landed.");
            }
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
