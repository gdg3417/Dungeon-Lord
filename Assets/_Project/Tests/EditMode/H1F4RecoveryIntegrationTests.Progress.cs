#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Levels, refunds, moving between floors, the second floor, and Heat in the native dungeon (activation PR 2, step 7).
    public partial class H1F4RecoveryIntegrationTests
    {
        const string Hoard = "placement.option.loot_node.glittering_hoard";
        static readonly string Goblin = MvpDungeonPlacementIds.GoblinOptionId, Skeleton = MvpDungeonPlacementIds.SkeletonOptionId;

        static object StateOf(OccupiedRootBench bench) => typeof(FineDetachedForeground).GetField("confirmed", TimedAny).GetValue(bench.Dungeon.Core);
        static double WalletOf(OccupiedRootBench bench) => OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).structureRuntime.ManaReserve;
        static MonsterContinuityRecord MonsterOf(OccupiedRootBench bench, string id) =>
            bench.Dungeon.Core.NativeContinuity.Records.Single(item => item.AssignmentId == id);

        // One draft with these changes, saved and opened again.
        static void Change(OccupiedRootBench bench, params FineRoomContentIntent[] changes)
        {
            var trial = bench.Dungeon.Copy();
            trial.Apply(FineNativeBootstrap.PlayerActionKind.RoomContent, Journal(bench, bench.Dungeon.Layout(),
                changes.Select((change, index) => change.Command(index + 1L)).ToArray()), bench.Validated);
            bench.Dungeon = trial;
            bench.Dungeon.StartVisitors(bench.Validated);
            bench.Save();
        }

        static string Refused(OccupiedRootBench bench, params FineRoomContentIntent[] changes)
        {
            try { bench.Dungeon.PreviewRoomContent(changes); return null; }
            catch (Exception error) when (error is InvalidDataException || error is InvalidOperationException) { return error.Message; }
        }

        static FineRoomRosterIntent Roster(OccupiedRootBench bench, string floor) =>
            new FineRoomRosterIntent { FloorInstanceId = floor, PriceIdentity = bench.Acquisition.Identity };
        static FineRoomRosterIntent Raise(OccupiedRootBench bench, string floor, string id, string option, int from, int to)
        {
            var intent = Roster(bench, floor);
            intent.Advances = new[] { new FineMonsterAdvance { AssignmentId = id, OptionId = option, Level = from, TargetLevel = to } };
            return intent;
        }
        static FineRoomRosterIntent GiveUp(OccupiedRootBench bench, string floor, string id, string option, int level)
        {
            var intent = Roster(bench, floor);
            intent.Retirements = new[] { new FineRetirement { AssignmentId = id, OptionId = option, Level = level } };
            return intent;
        }
        static FineRoomRosterIntent Bring(OccupiedRootBench bench, string from, string to, string id, string room, int x, int y)
        {
            var intent = Roster(bench, to);
            intent.RemovalIdentity = FineNativeRoomContent.RemovalIdentity(bench.Context.FineRemovalPolicy);
            intent.Transfers = new[] { new FineRoomTransfer { AssignmentId = id, SourceFloorInstanceId = from,
                Location = new FineDraftLocation { RoomInstanceId = room, Segment = -1, X = x, Y = y } } };
            return intent;
        }

        static string At(OccupiedRootBench bench, string floor, int x, int y) => bench.Dungeon.Placements.Single(item => !item.InCustody &&
            item.FloorInstanceId == floor && item.Local.Equals(new FineCell(x, y))).AssignmentId;

        static void Empty(OccupiedRootBench bench)
        {
            for (int second = 0; second < 600 && bench.Dungeon.Core.ObserveOccupiedFloors().Count > 0; second++) bench.Observe();
            Assert.That(bench.Dungeon.Core.ObserveOccupiedFloors(), Is.Empty, string.Join("\n", OccupiedRootBench.ConfirmedExpeditions(bench.Dungeon.Core).Values
                .Cast<object>().Where(party => !TimeInitialized(party, "RetiredAt")).Select(party => "floor " + PartyField<int>(party, "FloorOrdinal") + " " + Situation(party))));
        }

        // Levels cost what the current rules say, and giving up a monster or a trap gives back what they say.
        [Test, Timeout(600000)]
        public void H1FineLevelsAndRefundsFollowTheCurrentRules()
        {
            var bench = OccupiedRootBench.Build(single: true);
            string room = FirstRoom(bench), floor = bench.First;
            var terms = bench.Inputs.Monsters.Progression;
            Assert.That(bench.Acquisition.TryPrice(MvpDungeonPlacementIds.MonsterCategoryId, Goblin, out double goblin), Is.True);
            Assert.That(bench.Acquisition.TryPrice(MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId, out double trap), Is.True);
            Spend(bench, 900);

            var buy = Roster(bench, floor);
            buy.Purchases = new[] { Purchase(room, MvpDungeonPlacementIds.MonsterCategoryId, Goblin, 0, 0),
                Purchase(room, MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId, 10, 0) };
            buy.PurchaseLevels = new[] { 3, 0 };
            Change(bench, buy);
            Assert.That(WalletOf(bench), Is.EqualTo(900 - goblin - trap - terms.ProgressionMana(1, 3)).Within(1e-9));
            string monster = At(bench, floor, 0, 0), spike = At(bench, floor, 10, 0);
            Assert.That(MonsterOf(bench, monster).Level, Is.EqualTo(3));
            Assert.That(terms.TryGetStats(Goblin, 3, out var stats), Is.True);
            Assert.That(MonsterOf(bench, monster).Health, Is.EqualTo(stats.MaxHealth), "A new monster is healthy.");

            Assert.That(Refused(bench, Raise(bench, floor, monster, Skeleton, 3, 4)), Is.EqualTo(TransactionalDungeonDraft.StaleReason));
            double before = WalletOf(bench);
            Change(bench, Raise(bench, floor, monster, Goblin, 3, 4), Raise(bench, floor, monster, Goblin, 4, 5));
            Assert.That(WalletOf(bench), Is.EqualTo(before - terms.ProgressionMana(3, 5)).Within(1e-9));
            Assert.That(MonsterOf(bench, monster).Level, Is.EqualTo(5));

            // What the player sees is what the dungeon does, and nothing else is possible.
            Assert.That(Refused(bench, Raise(bench, floor, monster, Goblin, 4, 5)), Is.EqualTo(TransactionalDungeonDraft.StaleReason));
            Assert.That(Refused(bench, Raise(bench, floor, monster, Goblin, 5, terms.MaximumLevel + 1)), Is.EqualTo(MonsterProgressionRules.LevelCap));
            Assert.That(Refused(bench, Raise(bench, floor, monster, Goblin, 5, FirstLevelLimit + 1)), Is.EqualTo(FineNativeRoomContent.LevelResearchNeededReason));
            Assert.That(Refused(bench, GiveUp(bench, floor, monster, Goblin, 4)), Is.EqualTo(TransactionalDungeonDraft.StaleReason));
            Assert.That(Refused(bench, GiveUp(bench, floor, "nobody", Goblin, 1)), Is.EqualTo(TransactionalDungeonDraft.StaleReason));
            AssertPlayerText(MonsterProgressionRules.LevelCap);

            // The refund is that of the current game: `RetirementRefund` for a monster, the apparatus for a trap.
            before = WalletOf(bench);
            double refund = terms.RetirementRefund(MonsterOf(bench, monster).Investment), trapRefund = bench.Dungeon.Core.NativeApparatus.RefundBasis(spike);
            Assert.That(refund, Is.GreaterThan(0).And.LessThan(goblin + terms.ProgressionMana(1, 5)));
            Assert.That(trapRefund, Is.GreaterThan(0));
            Change(bench, GiveUp(bench, floor, monster, Goblin, 5), GiveUp(bench, floor, spike, MvpDungeonPlacementIds.SpikeTrapOptionId, 0));
            Assert.That(WalletOf(bench), Is.EqualTo(before + refund + trapRefund).Within(1e-9));
            Assert.That(bench.Dungeon.Placements, Is.Empty); Assert.That(bench.Dungeon.Core.NativeContinuity.Records, Is.Empty);

            // Bought and given up in one draft costs nothing.
            before = WalletOf(bench);
            var bought = BuyItems(bench, floor, Purchase(room, MvpDungeonPlacementIds.MonsterCategoryId, Goblin, 0, 0));
            string drafted = bench.Dungeon.PreviewRoomContent(bought).Single().Placements.Single().AssignmentId;
            Change(bench, bought, Raise(bench, floor, drafted, Goblin, 1, 2), GiveUp(bench, floor, drafted, Goblin, 2));
            Assert.That(WalletOf(bench), Is.EqualTo(before).Within(1e-9));
            Assert.That(bench.Dungeon.Placements, Is.Empty);

            // A replacement: the old one is refunded in the same step that buys the new one.
            Change(bench, BuyItems(bench, floor, Purchase(room, MvpDungeonPlacementIds.MonsterCategoryId, Goblin, 0, 0)));
            string old = At(bench, floor, 0, 0);
            before = WalletOf(bench); refund = terms.RetirementRefund(MonsterOf(bench, old).Investment);
            var replace = GiveUp(bench, floor, old, Goblin, 1);
            replace.Purchases = new[] { Purchase(room, MvpDungeonPlacementIds.MonsterCategoryId, Skeleton, 0, 0) };
            Assert.That(bench.Acquisition.TryPrice(MvpDungeonPlacementIds.MonsterCategoryId, Skeleton, out double skeleton), Is.True);
            Change(bench, replace);
            Assert.That(WalletOf(bench), Is.EqualTo(before + refund - skeleton).Within(1e-9));
            Assert.That(bench.Dungeon.Core.NativeContinuity.Records.Single().AssignmentId, Is.EqualTo(At(bench, floor, 0, 0)).And.Not.EqualTo(old));

            // Too little mana is refused before anything happens.
            Spend(bench, 1);
            string left = At(bench, floor, 0, 0);
            string reason = Refused(bench, Raise(bench, floor, left, Skeleton, 1, 2));
            Assert.That(reason, Is.Not.Null);
            AssertPlayerText(reason);
            Assert.That(MonsterOf(bench, left).Level, Is.EqualTo(1));
        }

        // Review 1, C3: a party on the first floor may still come down, so the monster there stays as the party will find it.
        [Test, Timeout(600000)]
        public void H1FineAMonsterThatAPartyMayStillMeetIsNotRaised()
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 700);
            string goblin = At(bench, bench.Second, 0, 0);
            var raise = Raise(bench, bench.Second, goblin, Goblin, 1, 2);
            Assert.That(Refused(bench, raise), Is.Null, "Nobody is there.");
            Assert.That(bench.Admit(), Is.True);
            bench.Observe();
            Assert.That(bench.Dungeon.Core.ObserveOccupiedFloors().Keys, Is.EquivalentTo(new[] { bench.First }));
            Assert.That(Refused(bench, raise), Is.EqualTo(MonsterCapturedObligations.Blocked));
            AssertPlayerText(MonsterCapturedObligations.Blocked);
            // Something new there is no such promise, and the same draft can hold both floors when both are free.
            var buy = BuyItems(bench, bench.Second, Purchase(bench.Second + ".room.player.0000", MvpDungeonPlacementIds.LootNodeCategoryId,
                MvpDungeonPlacementIds.BasicLootNodeOptionId, 14, 14));
            Assert.That(Refused(bench, buy), Is.Null);
            // The floor with the party can be changed too. The party keeps its own.
            string first = FirstRoom(bench);
            Assert.That(Refused(bench, BuyItems(bench, bench.First, Purchase(first, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.BasicLootNodeOptionId, 0, 0))), Is.Null);
            Assert.That(Refused(bench, Bring(bench, bench.Second, bench.First, goblin, first, 0, 0)), Is.Null);

            Empty(bench);
            var monster = MonsterOf(bench, goblin);
            if (monster.RevivalRequired || monster.Health == 0)
            {
                TestContext.WriteLine("The party killed it: " + Refused(bench, raise));
                // Review 1, C10: a dead monster on the next floor stays as it is while a party is on its way.
                if (bench.Admit())
                {
                    bench.Observe();
                    Assert.That(Refused(bench, raise), Is.EqualTo(MonsterCapturedObligations.Blocked), "A dead monster.");
                    Empty(bench);
                }
                for (int second = 0; second < 1200 && MonsterOf(bench, goblin).RevivalRequired; second++) { bench.Observe(); }
                Empty(bench);
            }
            Change(bench, raise);
            Assert.That(MonsterOf(bench, goblin).Level, Is.EqualTo(2));
            // It fights at its new level.
            Assert.That(bench.Admit(), Is.True);
            Empty(bench);
        }

        // Moving to another floor is one action, and one draft holds both floors.
        [Test, Timeout(600000)]
        public void H1FineOneDraftMovesItemsBetweenFloorsAndChangesBoth()
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 700);
            string first = FirstRoom(bench), second = bench.Second + ".room.player.0000";
            string goblin = At(bench, bench.Second, 0, 0), trap = At(bench, bench.Second, 2, 0);
            double before = WalletOf(bench);
            Assert.That(bench.Acquisition.TryPrice(MvpDungeonPlacementIds.MonsterCategoryId, Skeleton, out double skeleton), Is.True);
            Change(bench, Bring(bench, bench.Second, bench.First, goblin, first, 10, 10), Bring(bench, bench.Second, bench.First, trap, first, 3, 3),
                BuyItems(bench, bench.Second, Purchase(second, MvpDungeonPlacementIds.MonsterCategoryId, Skeleton, 0, 0)));
            Assert.That(WalletOf(bench), Is.EqualTo(before - skeleton).Within(1e-9), "Moving is free.");
            Assert.That(At(bench, bench.First, 10, 10), Is.EqualTo(goblin)); Assert.That(At(bench, bench.First, 3, 3), Is.EqualTo(trap));
            Assert.That(bench.Dungeon.Placements.Count(item => item.FloorInstanceId == bench.Second), Is.EqualTo(2));

            string Same(FineRoomContentIntent change) { try { change.Command(1); return Refused(bench, change); } catch (Exception error) { return error.GetType().Name; } }
            Assert.That(Same(Bring(bench, bench.First, bench.First, goblin, first, 0, 0)), Is.Not.Null, "The same floor is a move, not a transfer.");
            Assert.That(Refused(bench, Bring(bench, bench.Second, bench.First, goblin, first, 0, 0)), Is.EqualTo(TransactionalDungeonDraft.StaleReason));
            Assert.That(Refused(bench, Bring(bench, bench.First, bench.Second, goblin, second, 0, 0)), Is.Not.Null, "That place is taken.");
            // A visit goes through both floors with everything in its new place.
            Assert.That(bench.Admit(), Is.True);
            Empty(bench);
        }

        // Both layouts that the preview offers for the second floor can be built, opened, saved and walked through.
        [Test, Timeout(840000)]
        public void H1FineEveryOfferedLayoutOfTheSecondFloorWorks([Values(0, 1)] int choice)
        {
            var layouts = FineFloorLayouts.Load(File.ReadAllBytes(FineFloorLayouts.ProductionPath));
            Assert.That(layouts?.Length, Is.EqualTo(2));
            Assert.That(FineFloorLayouts.Load(null), Is.Null);
            Assert.That(FineFloorLayouts.Load(System.Text.Encoding.UTF8.GetBytes("{\"Schema\":\"fine_floor_layouts\",\"SchemaVersion\":1,\"Layouts\":[{}]}")), Is.Null);
            var bench = OccupiedRootBench.Build(single: true);
            string room = FirstRoom(bench);
            Change(bench, BuyItems(bench, bench.First, StarterItems(room)));
            void Act(FineNativeBootstrap.PlayerActionKind kind, byte[] journal = null)
            {
                var trial = bench.Dungeon.Copy();
                trial.Apply(kind, journal, bench.Validated);
                bench.Dungeon = trial; bench.Dungeon.StartVisitors(bench.Validated);
                bench.Save();
            }
            Act(FineNativeBootstrap.PlayerActionKind.FloorShell);
            Act(FineNativeBootstrap.PlayerActionKind.FloorLayout, Journal(bench, bench.Dungeon.Layout(), layouts[choice].Copy().Command(1)));
            Act(FineNativeBootstrap.PlayerActionKind.FloorActivation);
            string second = OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).validatedCanonicalSpatialState.Floors
                .Single(floor => floor.FloorInstanceId == bench.Second).Layout.Rooms.Single().RoomInstanceId;
            Change(bench, BuyItems(bench, bench.Second, Purchase(second, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.BasicLootNodeOptionId, 8, 8)));
            // Visitors keep coming, so the dungeon as a whole may never be empty here. Every visit still ends.
            bench.Saves = false;
            var core = bench.Dungeon.Core;
            var ended = new HashSet<string>(); int deep = 0, longest = 0;
            for (int second_ = 0; second_ < 1200 && deep < 2; second_++)
            {
                bench.Observe(); core = bench.Dungeon.Core;
                longest = Math.Max(longest, core.ObserveOccupiedFloors().Count);
                var outcome = OccupiedRootBench.RuntimeOf(core).runHistory?.LatestOutcome;
                if (outcome == null || !ended.Add(outcome.RunId)) continue;
                bool below = outcome.RoomResolutions.Any(item => item.FloorIndex == 1); if (below) deep++;
                TestContext.WriteLine($"FLOOR layout={choice} second={second_} {outcome.RunId} {outcome.ReasonKey} below={below}");
            }
            Assert.That(deep, Is.EqualTo(2), "Parties went through the second floor and left. Visits: " + ended.Count);
        }

        // What the current game makes of a visit, and what the native dungeon makes of the very same one: the same party with
        // the same deaths, the same rooms, reached items and loot.
        [Test, Timeout(840000)]
        public void H1FineTheSameVisitGivesTheSameHeatAndResultsAsInTheCurrentGame()
        {
            var different = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var advance = typeof(RunExecution).GetMethod("AdvanceCore", TimedAny);
            Func<CapturedTrap, TrapAuthorization> ready = _ => TrapAuthorization.Activated;
            int visits = 0, deaths = 0, extracted = 0, warmer = 0, cooler = 0, unmet = 0, wiped = 0;
            foreach (string shape in new[] { "bare", "loot", "hoard", "guarded", "deadly" })
            {
                var bench = OccupiedRootBench.Build();
                string room = FirstRoom(bench);
                bench.Saves = false;
                if (shape == "loot") PlaceUnchecked(bench, Purchase(room, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.BasicLootNodeOptionId, 5, 5));
                if (shape == "hoard") PlaceUnchecked(bench, Purchase(room, MvpDungeonPlacementIds.LootNodeCategoryId, Hoard, 5, 5));
                if (shape == "guarded") PlaceUnchecked(bench, StarterItems(room));
                if (shape == "deadly") PlaceUnchecked(bench, Purchase(room, MvpDungeonPlacementIds.MonsterCategoryId, Skeleton, 9, 9),
                    Purchase(room, MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId, 5, 9), Purchase(room, MvpDungeonPlacementIds.LootNodeCategoryId, Hoard, 14, 5));
                Assert.That(bench.Admit(), Is.True);
                object party = OccupiedRootBench.ConfirmedExpeditions(bench.Dungeon.Core).Values.Cast<object>().Single(item => !TimeInitialized(item, "RetiredAt"));
                var snapshot = PartyField<ActiveFloorRunSnapshot>(party, "Snapshot");
                var engine = (RunSimulationService)typeof(FineDetachedForeground).GetField("engine", TimedAny).GetValue(bench.Dungeon.Core);
                for (int sequence = 1; sequence <= 60; sequence++)
                {
                    var execution = new RunSimulationService(snapshot.Configuration, snapshot.LootConfiguration).StartManualSnapshot(sequence, snapshot.CopyForExecution());
                    // Every trap is ready, as in a dungeon that had time to repair them.
                    long step = 0;
                    while (!execution.IsTerminal) { advance.Invoke(execution, new object[] { 1, step++, false, null, ready }); }
                    var today = execution.TakeOutcome();
                    var rooms = JsonUtility.FromJson<RunOutcomeRecord>(JsonUtility.ToJson(today)).RoomResolutions;
                    bool left = today.ReasonKey == "run.reason.floor_exit", turned = today.ReasonKey == RunSimulationService.IneffectiveCombatReasonKey;
                    var native = engine.ComposeFineTerminal(snapshot, today.Party, sequence, Array.Empty<MvpDungeonPlacementEntry>(), Array.Empty<MvpDungeonPlacementEntry>(),
                        new[] { today.LootSummary }, turned, false, rooms, today.FloorTransitions, Array.Empty<BranchOutcomeEvidence>(), today.DepthObjective, left, !left && !turned && !today.Party.IsWiped);
                    string what = shape + " " + sequence + " " + today.ReasonKey;
                    void Same(string name, object expected, object actual)
                    {
                        string Text(object value) => value == null ? "null" : JsonUtility.ToJson(value);
                        if (Text(actual) != Text(expected)) different[name] = what + "\n  today:  " + Text(expected) + "\n  native: " + Text(actual);
                    }
                    Same("Heat", today.RunHeatDeltaSummary, native.RunHeatDeltaSummary);
                    Same("loot carried out", today.LootExtractionSummary, native.LootExtractionSummary);
                    Same("casualties", today.SurvivalSummary, native.SurvivalSummary);
                    Same("attraction", today.AdventurerAttractionSummary, native.AdventurerAttractionSummary);
                    Same("interest", today.AdventurerInterestForecastSummary, native.AdventurerInterestForecastSummary);
                    Same("demand", today.AdventurerDemandBudgetSummary, native.AdventurerDemandBudgetSummary);
                    Same("dungeon", today.ConfiguredRoutePlacementEffects, native.ConfiguredRoutePlacementEffects);
                    Same("reached", today.ReachedRoutePlacementEffects, native.ReachedRoutePlacementEffects);
                    Same("rewards", today.ClearedRewardPlacementEffects, native.ClearedRewardPlacementEffects);
                    for (int index = 0; index < rooms.Length; index++)
                    {
                        var expected = today.RoomResolutions[index]; var actual = native.RoomResolutions[index];
                        Assert.That((actual.LocalHeatPressureDelta, actual.CasualtyPressureHeatDelta, actual.CasualtyPressure, actual.CasualtyLootExtractionPenalty, actual.ManaPressureCost),
                            Is.EqualTo((expected.LocalHeatPressureDelta, expected.CasualtyPressureHeatDelta, expected.CasualtyPressure, expected.CasualtyLootExtractionPenalty, expected.ManaPressureCost)), what + " room " + index);
                    }
                    // Then the state: both use the same two stages, so the same change leaves the same Heat from any start.
                    foreach (double heat in new[] { 0d, 9.5, 24, 48.75 })
                        Assert.That(RunHeatStateApplyResolver.Resolve(snapshot.Configuration, heat, native.RunHeatDeltaSummary).HeatAfter,
                            Is.EqualTo(RunHeatStateApplyResolver.Resolve(snapshot.Configuration, heat, today.RunHeatDeltaSummary).HeatAfter), what);
                    double change = native.RunHeatDeltaSummary.FinalHeatDelta;
                    visits++; deaths += today.SurvivalSummary.DeathCount; extracted += today.LootExtractionSummary.TotalExtractedWorldValue;
                    if (change > 0) warmer++; if (change < 0) cooler++; if (today.Party.IsWiped) wiped++;
                    if (today.ReachedRoutePlacementEffects.ContributingOptionIds.Length == 0) unmet++;
                }
            }
            TestContext.WriteLine($"HEAT visits={visits} deaths={deaths} extracted={extracted} warmer={warmer} cooler={cooler} wiped={wiped} metNothing={unmet}");
            Assert.That(different, Is.Empty, string.Join("\n", different.Select(item => item.Key + ": " + item.Value)));
            Assert.That(deaths, Is.GreaterThan(0)); Assert.That(extracted, Is.GreaterThan(0)); Assert.That(warmer, Is.GreaterThan(0)); Assert.That(cooler, Is.GreaterThan(0));
        }

        // The screen says why nobody comes. The answer is the one that decides whether somebody comes.
        [Test, Timeout(600000)]
        public void H1FineTheScreenSaysWhyNobodyComes()
        {
            var bench = OccupiedRootBench.Build(single: true);
            bench.Saves = false;
            var items = StarterItems(FirstRoom(bench));
            var core = bench.Dungeon.Core;
            Assert.That(core.WhyNobodyComes(), Is.EqualTo("ui.native.visitors.no_monster"));
            PlaceUnchecked(bench, items[0]);
            // A monster alone attracts the first adventurers. Loot makes it more likely that they come back.
            Assert.That(FineDetachedForeground.NativeOpportunityInterval(OccupiedRootBench.RuntimeOf(bench.Dungeon.Core), bench.Context), Is.GreaterThan(0));
            Assert.That(bench.Dungeon.Core.WhyNobodyComes(), Is.Null);

            // After bad visits and with more and more Heat it is no longer worth the way.
            Assert.That(bench.Admit(), Is.True);
            Empty(bench);
            var runtime = OccupiedRootBench.RuntimeOf(bench.Dungeon.Core);
            runtime.runHistory.LatestOutcome.Success = false; runtime.runHistory.LatestOutcome.SurvivalSummary.DeathCount = 6;
            var inputs = bench.Context.RecoveryInputs;
            var seen = new HashSet<DetachedCanonicalWriteAuthority.VisitorObstacle>();
            for (int heat = 0; heat <= 100; heat += 5)
            {
                runtime.structureRuntime.Heat = heat;
                long interval = DetachedCanonicalWriteAuthority.ForecastOpportunityInterval(runtime.validatedCanonicalSpatialState, runtime,
                    inputs.Configuration, bench.Context.Production, inputs.TwoFloor, out var obstacle);
                Assert.That(obstacle, Is.EqualTo(interval > 0 ? DetachedCanonicalWriteAuthority.VisitorObstacle.None :
                    DetachedCanonicalWriteAuthority.VisitorObstacle.NotWorthIt), "heat " + heat);
                seen.Add(obstacle);
            }
            TestContext.WriteLine("Seen: " + string.Join(", ", seen));
            Assert.That(seen, Does.Contain(DetachedCanonicalWriteAuthority.VisitorObstacle.NotWorthIt));
        }

        // Every tier has its real effect in native play: less mana, and fewer visitors.
        [Test, Timeout(840000)]
        public void H1FineEachHeatTierChangesManaAndVisitorsAsInTheCurrentGame()
        {
            var tiers = new Dictionary<string, (double Mana, long Interval)>();
            foreach (double heat in new[] { 0d, 9.9, 10, 24.9, 25, 49 })
            {
                var bench = OccupiedRootBench.Build(single: true);
                bench.Saves = false;
                PlaceUnchecked(bench, StarterItems(FirstRoom(bench)));
                // The number of visitors follows the last visit and the Heat, so there is one first.
                Assert.That(bench.Admit(), Is.True);
                Empty(bench);
                var runtime = OccupiedRootBench.RuntimeOf(bench.Dungeon.Core);
                runtime.structureRuntime.Heat = heat; runtime.structureRuntime.ManaReserve = 100;
                // After a success the chances already come as fast as they can in every tier, in both systems. So this visit counts
                // as a failure, which leaves room for the effect of the Heat.
                long afterSuccess = FineDetachedForeground.NativeOpportunityInterval(runtime, bench.Context);
                Assert.That(runtime.runHistory.LatestOutcome.Success, Is.True);
                runtime.runHistory.LatestOutcome.Success = false;
                string tier = CurrentHeatTierResolver.Resolve(bench.Inputs.Configuration, heat).TierId;

                // The time between two chances for a visit, as it happens, right after the same first visit in every tier.
                object NextChance() => StateOf(bench).GetType().GetField("NextOpportunity", TimedAny).GetValue(StateOf(bench));
                // A visit that ends in between cools or heats the dungeon, so the Heat is put back until the chance comes.
                long first = (long)NextChance(), second = first, interval = 0;
                string visit = runtime.runHistory.LatestOutcome.RunId;
                for (int step = 0; step < 6000 && second == first; step++)
                {
                    var now = OccupiedRootBench.RuntimeOf(bench.Dungeon.Core);
                    now.structureRuntime.Heat = heat;
                    visit = now.runHistory.LatestOutcome.RunId;
                    interval = FineDetachedForeground.NativeOpportunityInterval(now, bench.Context);
                    bench.Dungeon.Advance(bench.Dungeon.PlayedThrough + 100, bench.Validated);
                    second = (long)NextChance();
                }
                Assert.That(second - first, Is.EqualTo(interval), "visitors at " + heat);
                Assert.That(visit, Is.EqualTo("run-1"), "The same visit came before in every tier.");

                Empty(bench);
                runtime = OccupiedRootBench.RuntimeOf(bench.Dungeon.Core);
                runtime.structureRuntime.Heat = heat; runtime.structureRuntime.ManaReserve = 100;
                // The current game's own services on a copy of the same dungeon.
                var online = (CanonicalPassiveManaService)typeof(FineDetachedForeground).GetField("passive", TimedAny).GetValue(bench.Dungeon.Core);
                var expected = bench.Dungeon.Core.CaptureNativeRuntime();
                expected.structureRuntime.Heat = heat; expected.structureRuntime.ManaReserve = 100;
                int seconds = 2 * bench.Inputs.Bootstrap.tickSeconds;
                for (int tick = 1; tick <= seconds / bench.Inputs.Bootstrap.tickSeconds; tick++)
                    Assert.That(online.ApplyTick(expected, bench.Inputs.Configuration, expected.totalTicks + 1).Applied, Is.True);
                bench.Observe(seconds);
                Assert.That(WalletOf(bench), Is.EqualTo(expected.structureRuntime.ManaReserve).Within(1e-9), "mana at " + heat);
                TestContext.WriteLine($"TIER heat={heat} {tier} mana/{seconds}s={expected.structureRuntime.ManaReserve - 100:F4} between chances={interval} ms, after a success {afterSuccess} ms");
                if (tiers.TryGetValue(tier, out var known)) Assert.That(known.Mana, Is.EqualTo(expected.structureRuntime.ManaReserve - 100).Within(1e-9));
                tiers[tier] = (expected.structureRuntime.ManaReserve - 100, Math.Max(interval, tiers.TryGetValue(tier, out var old) ? old.Interval : 0));
            }
            Assert.That(tiers.Count, Is.EqualTo(3));
            Assert.That(tiers[CurrentHeatTierResolver.NoticeTierId].Mana, Is.LessThan(tiers[CurrentHeatTierResolver.PeaceTierId].Mana));
            Assert.That(tiers[CurrentHeatTierResolver.ConcernTierId].Mana, Is.LessThan(tiers[CurrentHeatTierResolver.NoticeTierId].Mana));
            Assert.That(tiers[CurrentHeatTierResolver.ConcernTierId].Interval, Is.GreaterThan(tiers[CurrentHeatTierResolver.PeaceTierId].Interval));
        }

        // Visitors stay away for as long as this play goes on.
        static void NoVisitors(OccupiedRootBench bench) =>
            StateOf(bench).GetType().GetField("NextOpportunity", TimedAny).SetValue(StateOf(bench), bench.Dungeon.PlayedThrough + 1_000_000_000L);

        // A party that died in a dungeon of Concern keeps everybody away. When a party that is still inside leaves well, or the
        // Heat has fallen, the visitors come back without any building, as in the current game.
        [Test, Timeout(600000)]
        public void H1FineVisitorsWhoStayedAwayComeBackWithoutAnEdit()
        {
            foreach (string how in new[] { "a later visit ends well", "the Heat has fallen" })
            {
                var bench = OccupiedRootBench.Build(single: true);
                bench.Saves = false;
                PlaceUnchecked(bench, StarterItems(FirstRoom(bench)));
                Assert.That(bench.Admit(), Is.True);
                Empty(bench);
                object Field(string name) => StateOf(bench).GetType().GetField(name, TimedAny).GetValue(StateOf(bench));
                long Interval() => FineDetachedForeground.NativeOpportunityInterval(OccupiedRootBench.RuntimeOf(bench.Dungeon.Core), bench.Context);
                bool inside = how == "a later visit ends well";
                if (inside) Assert.That(bench.Admit(), Is.True);
                var runtime = OccupiedRootBench.RuntimeOf(bench.Dungeon.Core);
                runtime.structureRuntime.Heat = 40; runtime.runHistory.LatestOutcome.Success = false;
                runtime.runHistory.LatestOutcome.SurvivalSummary.DeathCount = 6;
                Assert.That(Interval(), Is.Zero, how + ": nobody wants to come.");
                StateOf(bench).GetType().GetField("NextOpportunity", TimedAny).SetValue(StateOf(bench), null);
                if (!inside)
                {
                    bench.Observe(120);
                    Assert.That(Field("NextOpportunity"), Is.Null, how + ": nobody comes while nothing changes.");
                    OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).structureRuntime.Heat = 0;
                    OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).runHistory.LatestOutcome.SurvivalSummary.DeathCount = 1;
                    bench.Observe(bench.Inputs.Bootstrap.tickSeconds + 1);
                }
                else
                {
                    OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).structureRuntime.Heat = 25;
                    Empty(bench);
                }
                Assert.That(Interval(), Is.GreaterThan(0), how);
                Assert.That(Field("NextOpportunity"), Is.Not.Null, how);
                int ordinal = OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).runHistory.NextRunSequence;
                for (int second = 0; second < 200 && OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).runHistory.NextRunSequence == ordinal; second++) bench.Observe();
                Assert.That(OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).runHistory.NextRunSequence, Is.GreaterThan(ordinal), how + ": a party comes.");
            }
        }

        // Research changes the dungeon only when the rules of the current game accept it. A refusal leaves everything as it was.
        [Test, Timeout(600000)]
        public void H1FineResearchThatIsRefusedChangesNothing()
        {
            var bench = OccupiedRootBench.Build(single: true);
            PlaceUnchecked(bench, StarterItems(FirstRoom(bench)));
            string Runtime() => JsonUtility.ToJson(OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).structureRuntime) +
                JsonUtility.ToJson(OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).researchProgress);
            string Refusal(Func<SaveData, PlayerResearchActionResult> stage)
            {
                try { bench.Dungeon.Copy().Apply(FineNativeBootstrap.PlayerActionKind.Research, null, bench.Validated, stage); return null; }
                catch (InvalidOperationException error) { return error.Message; }
            }
            string before = Runtime();
            Assert.That(Refusal(save => { save.structureRuntime.ManaReserve -= 5; return new PlayerResearchActionResult { FeedbackLocalizationKey = "ui.player_research.blocked.mana" }; }),
                Is.EqualTo("ui.player_research.blocked.mana"));
            Assert.That(Runtime(), Is.EqualTo(before));
            Assert.That(Refusal(null), Is.Not.Null);
            Assert.That(Runtime(), Is.EqualTo(before));
        }

        // Drafts with levels, moves between floors or retirements have their own exact form. Drafts without keep their bytes.
        [Test]
        public void H1FineDraftsWithLevelsTransfersAndRetirementsHaveOneExactForm()
        {
            var bench = OccupiedRootBench.Build();
            string layout = bench.Dungeon.Layout(), first = FirstRoom(bench), goblin = At(bench, bench.Second, 0, 0);
            var plain = BuyItems(bench, bench.First, StarterItems(first));
            byte[] old = Journal(bench, layout, plain.Command(1));
            StringAssert.DoesNotContain("Roster", System.Text.Encoding.UTF8.GetString(old));
            var levels = Roster(bench, bench.First); levels.Purchases = StarterItems(first); levels.PurchaseLevels = new[] { 2, 0, 0 };
            var changes = new FineRoomContentIntent[] { levels, Raise(bench, bench.Second, goblin, Goblin, 1, 2), Bring(bench, bench.Second, bench.First, goblin, first, 9, 9),
                GiveUp(bench, bench.First, goblin, Goblin, 2) };
            foreach (var change in changes)
            {
                byte[] bytes = Journal(bench, layout, change.Command(1));
                CollectionAssert.AreEqual(bytes, DungeonDraftFormat.Encode(DungeonDraftFormat.Parse(bytes)));
                Assert.That(DungeonDraftFormat.Parse(bytes).Commands.Single().FineRoomContent, Is.InstanceOf<FineRoomRosterIntent>());
            }
            byte[] mixed = Journal(bench, layout, plain.Command(1), changes[1].Command(2));
            var parsed = DungeonDraftFormat.Parse(mixed);
            Assert.That(parsed.Commands[0].FineRoomContent, Is.Not.InstanceOf<FineRoomCustodyIntent>(), "A plain change stays plain.");
            CollectionAssert.AreEqual(mixed, DungeonDraftFormat.Encode(parsed));
            // Wrong contents are refused, not repaired.
            var broken = new List<FineRoomRosterIntent> { Roster(bench, bench.First), Raise(bench, bench.Second, goblin, Goblin, 2, 2), GiveUp(bench, bench.First, "", Goblin, 1),
                Bring(bench, bench.First, bench.First, goblin, first, 1, 1) };
            var missing = Bring(bench, bench.Second, bench.First, goblin, first, 1, 1); missing.RemovalIdentity = null; broken.Add(missing);
            var short_ = Roster(bench, bench.First); short_.Purchases = StarterItems(first); short_.PurchaseLevels = new[] { 2 }; broken.Add(short_);
            var trap = Roster(bench, bench.First); trap.Purchases = StarterItems(first); trap.PurchaseLevels = new[] { 1, 1, 0 }; broken.Add(trap);
            foreach (var change in broken) Assert.That(change.HasExactPayload, Is.False, JsonUtility.ToJson(change));

            // The draft file takes them one after the other, like every other change.
            var store = DetachedCanonicalWriteAuthority.OpenFineRoomContentDraft(bench.Path, bench.Files, bench.Live.Session, bench.Context, bench.Profile);
            byte[] empty = Journal(bench, layout);
            Assert.That(store.Write(null, empty), Is.True);
            var journal = DungeonDraftFormat.Parse(empty);
            byte[] last = empty;
            for (int count = 1; count <= 3; count++)
            {
                journal.Commands = new[] { plain.Command(1), changes[1].Command(2), changes[2].Command(3) }.Take(count).ToArray(); journal.PrefixSequence = count;
                byte[] next = DungeonDraftFormat.Encode(journal);
                Assert.That(store.Write(last, next), Is.True, "change " + count);
                CollectionAssert.AreEqual(next, store.Read());
                last = next;
            }
        }
    }
}
#endif
