#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Building while adventurers are inside (owner decision D1; Renovation-And-Occupied-Building-Design-2026-12-23.md, sections
    // 4 and 9). A party plays the dungeon as it was when the party came in.
    public partial class H1F4RecoveryIntegrationTests
    {
        const string LootCategory = MvpDungeonPlacementIds.LootNodeCategoryId, TrapCategory = MvpDungeonPlacementIds.TrapCategoryId,
            MonsterCategory = MvpDungeonPlacementIds.MonsterCategoryId, Cache = "placement.option.loot_node.hidden_cache";

        static object OnlyParty(OccupiedRootBench bench) => LiveParties(bench.Dungeon.Core).Single();
        static int RunOf(object party) => PartyField<int>(party, "Sequence");
        static FineMotion MotionOf(object party) => PartyField<FineMotion>(party, "Motion");
        static string BodyOf(object party, string assignment) => Gameplay.RunSimulation.RunSimulationService.RunId(RunOf(party)) + "/" + assignment;
        static int CopyHealth(object party, string monster) =>
            MotionOf(party).InspectCommitted().Where(body => body.Id == BodyOf(party, monster)).Select(body => body.Health).SingleOrDefault();
        static long[] ConditionCounters(OccupiedRootBench bench) => ((long[])StateOf(bench).GetType().GetField("ConditionRevisions", TimedAny).GetValue(StateOf(bench))).ToArray();

        static FineRoomCustodyIntent Store(OccupiedRootBench bench, string floor, params string[] ids) => new FineRoomCustodyIntent {
            FloorInstanceId = floor, PriceIdentity = bench.Acquisition.Identity,
            RemovalIdentity = FineNativeRoomContent.RemovalIdentity(bench.Context.FineRemovalPolicy), Returns = ids };

        static FineRoomContentIntent Shift(OccupiedRootBench bench, string floor, string id, int x, int y)
        {
            var item = bench.Dungeon.Placements.Single(placed => placed.AssignmentId == id);
            return new FineRoomContentIntent { FloorInstanceId = floor, PriceIdentity = bench.Acquisition.Identity, Moves = new[] { new FineDraftReposition {
                AssignmentId = id, FloorInstanceId = floor,
                Source = new FineDraftLocation { RoomInstanceId = item.RoomInstanceId, Segment = -1, X = item.Local.X, Y = item.Local.Y, QuarterTurns = (int)item.Orientation },
                Destination = new FineDraftLocation { RoomInstanceId = item.RoomInstanceId, Segment = -1, X = x, Y = y } } } };
        }

        // One party fights a strong monster, and in the middle of the fight the player does something with it. What the party
        // does to its own copy is what the dungeon is charged with, whatever happened to the real one (review 1, C2).
        [Test, Timeout(600000)]
        public void H1FineDamageIsChargedToTheMonsterWhereverItIs([Values("stays", "moved", "stored", "retired", "other floor", "healed", "nearly dead")] string what)
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 5000);
            string room = FirstRoom(bench);
            var terms = bench.Inputs.Monsters.Progression;
            var buy = Roster(bench, bench.First);
            buy.Purchases = new[] { Purchase(room, MonsterCategory, Skeleton, 7, 8), Purchase(room, LootCategory, Cache, 16, 16) };
            buy.PurchaseLevels = new[] { terms.MaximumLevel, 0 };
            Change(bench, buy);
            string monster = At(bench, bench.First, 7, 8);
            Assert.That(terms.TryGetStats(Skeleton, terms.MaximumLevel, out var stats), Is.True);
            Assert.That(MonsterOf(bench, monster).Health, Is.EqualTo(stats.MaxHealth));
            Assert.That(bench.Admit(), Is.True);
            int run = RunOf(OnlyParty(bench));
            for (int second = 0; CopyHealth(Party(bench, run), monster) == stats.MaxHealth; second++)
            {
                Assert.That(second, Is.LessThan(60), "The fight starts.");
                bench.Observe();
            }
            int copy = CopyHealth(Party(bench, run), monster);
            Assert.That(copy, Is.GreaterThan(0), "It is still alive.");
            Assert.That(MonsterOf(bench, monster).Health, Is.EqualTo(copy));

            if (what == "moved") Change(bench, Shift(bench, bench.First, monster, 0, 12));
            else if (what == "stored") Change(bench, Store(bench, bench.First, monster));
            else if (what == "retired") Change(bench, GiveUp(bench, bench.First, monster, Skeleton, terms.MaximumLevel));
            else if (what == "other floor") Change(bench, Bring(bench, bench.First, bench.Second, monster, bench.Second + ".room.player.0000", 12, 12));
            else if (what == "healed" || what == "nearly dead")
            {
                var continuity = (MonsterContinuityState)StateOf(bench).GetType().GetField("Continuity", TimedAny).GetValue(StateOf(bench));
                continuity.Records.Single(item => item.AssignmentId == monster).Health = what == "healed" ? stats.MaxHealth : 1;
                bench.Save();
            }
            Assert.That(CopyHealth(Party(bench, run), monster), Is.EqualTo(copy), "The change does not touch the party's own monster.");
            bool owned = what != "retired", hit = false;
            int real = owned ? MonsterOf(bench, monster).Health : 0;
            var counters = ConditionCounters(bench);
            for (int second = 0; second < 300 && Inside(bench, run); second++)
            {
                bench.Observe();
                if (!Inside(bench, run)) break;
                if (PartyField<int>(Party(bench, run), "FloorOrdinal") != 0) break;
                int left = CopyHealth(Party(bench, run), monster), damage = copy - left;
                copy = left;
                if (!owned) { Assert.That(bench.Dungeon.Core.NativeContinuity.Records.Any(item => item.AssignmentId == monster), Is.False); hit |= damage > 0; continue; }
                int now = MonsterOf(bench, monster).Health;
                // On the other floor nobody is, so it heals there with the player's mana. Nothing else heals.
                if (what == "other floor") { if (damage > 0) { hit = true; Assert.That(ConditionCounters(bench)[1], Is.GreaterThan(counters[1])); } }
                else
                {
                    Assert.That(now, Is.EqualTo(Math.Max(0, real - damage)), $"second {second}: {damage} damage");
                    Assert.That(MonsterOf(bench, monster).RevivalRequired, Is.EqualTo(now == 0));
                    hit |= damage > 0;
                }
                if (what == "stored") Assert.That(ConditionCounters(bench), Is.EqualTo(counters), "Nothing heals in storage.");
                real = now;
                if (copy == 0) break;
            }
            Assert.That(hit, Is.True, "The fight went on after the change.");
            TestContext.WriteLine($"{what}: copy={copy} real={(owned ? MonsterOf(bench, monster).Health : -1)} of {stats.MaxHealth}");
            Empty(bench);
        }

        // The same visit twice. In one of them the player moves, stores, buys and gives up things on both floors while the
        // party is inside. The party finds, wins and loses the same, and only the next one sees the new floors.
        [Test, Timeout(840000)]
        public void H1FineAVisitEndsTheSameWhateverThePlayerBuildsMeanwhile()
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 900);
            string first = FirstRoom(bench), second = bench.Second + ".room.player.0000";
            string trap = At(bench, bench.Second, 2, 0), below = At(bench, bench.Second, 0, 0), lootBelow = At(bench, bench.Second, 6, 6);
            // A trap that is gone does not fire, which is its own rule and its own test.
            Change(bench, GiveUp(bench, bench.Second, trap, MvpDungeonPlacementIds.SpikeTrapOptionId, 0));
            Change(bench, BuyItems(bench, bench.First, Purchase(first, MonsterCategory, Goblin, 4, 14), Purchase(first, MonsterCategory, Skeleton, 14, 14),
                Purchase(first, LootCategory, Cache, 16, 6)));
            string goblin = At(bench, bench.First, 4, 14), skeleton = At(bench, bench.First, 14, 14), loot = At(bench, bench.First, 16, 6);
            var plain = bench.Twin();
            Assert.That(bench.Admit() && plain.Admit(), Is.True);
            int run = RunOf(OnlyParty(bench));
            Func<int, bool> changed = floor => bench.Dungeon.Core.ObserveOccupiedFloors()[floor == 0 ? bench.First : bench.Second].ChangedSince;
            bench.Observe(); plain.Observe();
            Assert.That(changed(0), Is.False);
            Change(bench, Store(bench, bench.First, loot, goblin), Shift(bench, bench.First, skeleton, 0, 5),
                BuyItems(bench, bench.First, Purchase(first, TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId, 8, 6), Purchase(first, MonsterCategory, Goblin, 9, 9)),
                Store(bench, bench.Second, lootBelow), GiveUp(bench, bench.Second, below, Goblin, 1),
                BuyItems(bench, bench.Second, Purchase(second, MonsterCategory, Skeleton, 9, 9)));
            Assert.That(changed(0), Is.True, "The player is told that this party still has the old floor.");
            bool down = false;
            for (int seconds = 0; Inside(bench, run); seconds++)
            {
                Assert.That(seconds, Is.LessThan(600), Situation(Party(bench, run)));
                bench.Observe(); plain.Observe();
                Assert.That(Inside(plain, run), Is.EqualTo(Inside(bench, run)));
                if (!Inside(bench, run)) break;
                object here = Party(bench, run), there = Party(plain, run);
                Assert.That(MotionOf(here).CanonicalProjection(), Is.EqualTo(MotionOf(there).CanonicalProjection()), "Every step, second " + seconds);
                Assert.That(PartyField<HashSet<FineCell>>(here, "Known").SetEquals(PartyField<HashSet<FineCell>>(there, "Known")), Is.True);
                if (PartyField<int>(here, "FloorOrdinal") == 1 && !down) { down = true; Assert.That(changed(1), Is.True); }
            }
            string Outcome(OccupiedRootBench of) => JsonUtility.ToJson(OccupiedRootBench.RuntimeOf(of.Dungeon.Core).runHistory.RecentOutcomes
                .Single(item => item.RunId == Gameplay.RunSimulation.RunSimulationService.RunId(run)));
            TestContext.WriteLine($"down={down} {Outcome(bench)}");
            Assert.That(Outcome(bench), Is.EqualTo(Outcome(plain)));
            // The next party has the new floor.
            for (int seconds = 0; !bench.Admit(); seconds++) { Assert.That(seconds, Is.LessThan(600)); bench.Observe(); }
            Assert.That(changed(0), Is.False);
            Assert.That(MotionOf(OnlyParty(bench)).InspectCommitted().Any(body => !body.Adventurer && body.Id.EndsWith(goblin, StringComparison.Ordinal)), Is.False);
            Empty(bench);
        }

        // A trap in the way of everybody. It is used by the party, or gone from where the party would have met it (review 1, C4).
        [Test, Timeout(600000)]
        public void H1FineATrapThatIsGoneHoldsNobodyUp([Values("stays", "inside its tile", "other tile", "stored", "retired")] string what)
        {
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench, 900);
            string room = FirstRoom(bench);
            Change(bench, BuyItems(bench, bench.First, Purchase(room, TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId, 5, 5),
                Purchase(room, TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId, 10, 5), Purchase(room, LootCategory, Cache, 16, 16)));
            string left = At(bench, bench.First, 5, 5), right = At(bench, bench.First, 10, 5);
            Assert.That(bench.Admit(), Is.True);
            object before = OnlyParty(bench);
            int run = RunOf(before);
            if (what == "inside its tile") Change(bench, Shift(bench, bench.First, left, 6, 6), Shift(bench, bench.First, right, 11, 6));
            if (what == "other tile") Change(bench, Shift(bench, bench.First, left, 0, 15), Shift(bench, bench.First, right, 5, 15));
            if (what == "stored") Change(bench, Store(bench, bench.First, left, right));
            if (what == "retired") Change(bench, GiveUp(bench, bench.First, left, MvpDungeonPlacementIds.SpikeTrapOptionId, 0),
                GiveUp(bench, bench.First, right, MvpDungeonPlacementIds.SpikeTrapOptionId, 0));
            bool gone = what != "stays" && what != "inside its tile", held = false, used = false;
            // The same visit without closing the game: only then the screens know what each trap did, as in the current game.
            var open = bench.Twin();
            open.Saves = false;
            for (int second = 0; Inside(open, run); second++) { Assert.That(second, Is.LessThan(300)); open.Observe(); }
            for (int second = 0; Inside(bench, run); second++)
            {
                Assert.That(second, Is.LessThan(300));
                bench.Observe();
                if (!Inside(bench, run)) break;
                held |= MotionOf(Party(bench, run)).InspectCommitted().Any(body => MotionOf(Party(bench, run)).Held(body.Id));
                used |= PartyField<HashSet<string>>(Party(bench, run), "ReachedAssignments").Overlaps(new[] { left, right });
            }
            var outcome = OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).runHistory.LatestOutcome;
            TestContext.WriteLine($"{what}: held={held} used={used} cleared={outcome.ClearedRoomCount} {JsonUtility.ToJson(outcome.RoomResolutions)}");
            Assert.That(held, Is.EqualTo(!gone)); Assert.That(used, Is.EqualTo(!gone));
            Assert.That(JsonUtility.ToJson(OccupiedRootBench.RuntimeOf(open.Dungeon.Core).runHistory.LatestOutcome), Is.EqualTo(JsonUtility.ToJson(outcome)));
            var lines = TrapLines(open);
            lines.ForEach(line => TestContext.WriteLine(line));
            Assert.That(lines.Count, Is.EqualTo(1), "The party passes one of the two traps, and there is one line for each trap it meets.");
            Assert.That(lines.All(line => System.Text.RegularExpressions.Regex.IsMatch(line, gone
                ? "^Spike Trap passed without activation . apparatus (moved|removed)$" : "^Spike Trap: [1-9][0-9]* party HP lost\\. ")), Is.True);
            Assert.That(TrapLines(bench), Is.Empty);
            if (gone) Assert.That(outcome.ClearedRoomCount, Is.EqualTo(1), "The room counts as cleared.");
        }

        // What the result of the last visit says about traps, word for word.
        private static List<string> TrapLines(OccupiedRootBench bench)
        {
            var texts = File.ReadAllText("Assets/_Project/Data/Bootstrap/string_table_en.json");
            string Text(string key)
            {
                var found = System.Text.RegularExpressions.Regex.Match(texts, "\"key\"\\s*:\\s*\"" +
                    System.Text.RegularExpressions.Regex.Escape(key) + "\"\\s*,\\s*\"text\"\\s*:\\s*\"([^\"]+)\"");
                Assert.That(found.Success, Is.True, key);
                return found.Groups[1].Value;
            }
            var told = bench.Dungeon.Core.DescribeNativeVisits(bench.Dungeon.Core.CaptureNativeRuntime()).runHistory.LatestOutcome;
            return DungeonBuilder.M0.ProductionDungeonPresenter.ForegroundOutcome(told, Text, System.Globalization.CultureInfo.InvariantCulture,
                option => option == MvpDungeonPlacementIds.SpikeTrapOptionId ? "Spike Trap" : option).Split('\n').Where(line => line.StartsWith("Spike Trap", StringComparison.Ordinal)).ToList();
        }

        // A trap that is not restored yet does nothing and holds nobody up, as in the current game, and the player is told why.
        // With `closing` the game is closed and opened again at every step.
        [Test, Timeout(600000)]
        public void H1FineAUsedTrapDoesNothingAndTheResultTellsWhy([Values] bool closing)
        {
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench, 900);
            bench.Saves = closing;
            Change(bench, BuyItems(bench, bench.First, Purchase(FirstRoom(bench), TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId, 5, 5),
                Purchase(FirstRoom(bench), LootCategory, Cache, 16, 16)));
            string trap = At(bench, bench.First, 5, 5);
            for (int visit = 0; visit < 2; visit++)
            {
                void Next() { OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).structureRuntime.ManaReserve = 0; bench.Observe(); } // Nothing to restore it with.
                for (int second = 0; !bench.Admit(); second++) { Assert.That(second, Is.LessThan(600)); Next(); }
                int run = RunOf(OnlyParty(bench));
                Assert.That(bench.Dungeon.Core.Ready(trap), Is.EqualTo(visit == 0));
                bool held = false;
                for (int second = 0; Inside(bench, run); second++)
                {
                    Assert.That(second, Is.LessThan(300));
                    held |= MotionOf(Party(bench, run)).InspectCommitted().Any(body => MotionOf(Party(bench, run)).Held(body.Id));
                    Next();
                }
                Assert.That(held, Is.EqualTo(visit == 0), "Only a trap that is ready holds somebody up.");
                if (closing) continue; // The lines about traps are only there while the game stays open.
                string line = TrapLines(bench).Single();
                TestContext.WriteLine(line);
                Assert.That(line, visit == 0 ? (NUnit.Framework.Constraints.IResolveConstraint)Does.StartWith("Spike Trap: ") : Does.EndWith("unready"));
            }
        }

        // A monster is not raised while a party still meets it, wherever the player has put it since (review 1, C3).
        [Test, Timeout(600000)]
        public void H1FineAMonsterIsNotRaisedWhileAPartyHasItInItsOwnPlan()
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 900);
            string first = FirstRoom(bench), below = At(bench, bench.Second, 0, 0);
            Change(bench, BuyItems(bench, bench.First, Purchase(first, MonsterCategory, Goblin, 7, 8), Purchase(first, LootCategory, Cache, 16, 16)));
            string near = At(bench, bench.First, 7, 8);
            Assert.That(bench.Admit(), Is.True);
            int run = RunOf(OnlyParty(bench));
            Assert.That(Refused(bench, Raise(bench, bench.First, near, Goblin, 1, 2)), Is.EqualTo(MonsterCapturedObligations.Blocked), "On the floor of the party.");
            Change(bench, Store(bench, bench.First, near), Store(bench, bench.Second, below));
            Assert.That(Refused(bench, Raise(bench, bench.First, near, Goblin, 1, 2)), Is.EqualTo(MonsterCapturedObligations.Blocked), "In storage now.");
            Assert.That(Refused(bench, Raise(bench, bench.Second, below, Goblin, 1, 2)), Is.EqualTo(MonsterCapturedObligations.Blocked), "The party still comes down.");
            // What came later has nothing to do with this party.
            Change(bench, BuyItems(bench, bench.First, Purchase(first, MonsterCategory, Goblin, 0, 0)));
            Assert.That(Refused(bench, Raise(bench, bench.First, At(bench, bench.First, 0, 0), Goblin, 1, 2)), Is.Null);
            for (int second = 0; Inside(bench, run) && CopyHealth(Party(bench, run), near) > 0; second++) { Assert.That(second, Is.LessThan(300)); bench.Observe(); }
            Assert.That(Inside(bench, run), Is.True, "The party beat the monster and goes on.");
            Assert.That(PartyField<int>(Party(bench, run), "FloorOrdinal"), Is.Zero);
            Assert.That(Refused(bench, Raise(bench, bench.First, near, Goblin, 1, 2)), Is.Not.EqualTo(MonsterCapturedObligations.Blocked), "The party is done with it.");
            Assert.That(Refused(bench, Raise(bench, bench.Second, below, Goblin, 1, 2)), Is.EqualTo(MonsterCapturedObligations.Blocked));
            Empty(bench);
            Assert.That(Refused(bench, Raise(bench, bench.Second, below, Goblin, 1, 2)), Is.Not.EqualTo(MonsterCapturedObligations.Blocked));
        }

        // A player who builds all the time, at random, while parties play and fight. One dungeon is saved and opened again after
        // every second, the other never, and both stay the same.
        [Test, Timeout(840000)]
        public void H1FineBuildingAtRandomWhileAdventurersAreInside()
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 5000);
            string first = FirstRoom(bench), second = bench.Second + ".room.player.0000";
            Change(bench, BuyItems(bench, bench.First, Purchase(first, MonsterCategory, Goblin, 9, 12), Purchase(first, TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId, 5, 3),
                Purchase(first, LootCategory, Cache, 0, 16)));
            var twin = bench.Twin();
            twin.Saves = false;
            // The same draft without a save of its own.
            void Both(FineRoomContentIntent change)
            {
                foreach (var one in new[] { bench, twin })
                {
                    var trial = one.Dungeon.Copy();
                    trial.Apply(FineNativeBootstrap.PlayerActionKind.RoomContent, Journal(one, one.Dungeon.Layout(), change.Command(1)), one.Validated);
                    one.Dungeon = trial;
                    one.Dungeon.StartVisitors(one.Validated);
                }
            }
            var random = new System.Random(11);
            var done = new SortedDictionary<string, int>(StringComparer.Ordinal);
            int inside = 0, fighting = 0, older = 0;
            // Enough to buy with all the time. The store holds 1,000, and more is refused at the next second.
            void Fund(OccupiedRootBench one) => OccupiedRootBench.RuntimeOf(one.Dungeon.Core).structureRuntime.ManaReserve = 900;
            for (int step = 0; step < 110; step++)
            {
                Fund(bench); Fund(twin);
                Assert.That(twin.Admit(), Is.EqualTo(bench.Admit()));
                if (step % 2 == 1)
                {
                    string floor = random.Next(3) == 0 ? bench.Second : bench.First, room = floor == bench.First ? first : second;
                    string other = floor == bench.First ? bench.Second : bench.First;
                    var here = bench.Dungeon.Placements.Where(item => !item.InCustody && item.FloorInstanceId == floor).ToArray();
                    var there = bench.Dungeon.Placements.Where(item => !item.InCustody && item.FloorInstanceId == other).ToArray();
                    var stored = bench.Dungeon.Placements.Where(item => item.InCustody).ToArray();
                    int x = random.Next(0, 18), y = random.Next(0, 18), kind = random.Next(6);
                    FineRoomContentIntent change = null; string name = null;
                    if (kind == 0 && here.Length > 0) { name = "move"; change = Shift(bench, floor, here[random.Next(here.Length)].AssignmentId, x, y); }
                    else if (kind == 1 && here.Length > 2) { name = "store"; change = Store(bench, floor, here[random.Next(here.Length)].AssignmentId); }
                    else if (kind == 2 && stored.Length > 0)
                    {
                        name = "place";
                        var back = new FineRoomCustodyIntent { FloorInstanceId = floor, PriceIdentity = bench.Acquisition.Identity };
                        back.Redeployments = new[] { new FineRoomRedeployment { AssignmentId = stored[random.Next(stored.Length)].AssignmentId,
                            Location = new FineDraftLocation { RoomInstanceId = room, Segment = -1, X = x, Y = y } } };
                        change = back;
                    }
                    else if (kind == 3 && there.Length > 2) { name = "bring"; change = Bring(bench, other, floor, there[random.Next(there.Length)].AssignmentId, room, x, y); }
                    else if (kind == 4)
                    {
                        name = "buy";
                        change = BuyItems(bench, floor, random.Next(3) == 0 ? Purchase(room, TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId, x, y)
                            : random.Next(2) == 0 ? Purchase(room, LootCategory, Cache, x, y) : Purchase(room, MonsterCategory, random.Next(2) == 0 ? Goblin : Skeleton, x, y));
                    }
                    else if (here.Length > 2)
                    {
                        var item = here[random.Next(here.Length)];
                        var record = bench.Dungeon.Core.NativeContinuity.Records.SingleOrDefault(monster => monster.AssignmentId == item.AssignmentId);
                        if (record != null)
                        {
                            name = "retire";
                            string option = bench.Dungeon.Core.CaptureNativeRuntime().spatialFloors.SelectMany(floors => floors.RoomContents.Assignments)
                                .Single(assignment => assignment.AssignmentId == item.AssignmentId).OptionId;
                            change = GiveUp(bench, floor, item.AssignmentId, option, record.Level);
                        }
                    }
                    if (change != null)
                    {
                        string refused = Refused(bench, change);
                        Assert.That(Refused(twin, change), Is.EqualTo(refused));
                        string key = name + (refused == null ? string.Empty : " refused: " + refused);
                        done[key] = done.TryGetValue(key, out int count) ? count + 1 : 1;
                        if (refused == null)
                        {
                            var occupied = bench.Dungeon.Core.ObserveOccupiedFloors();
                            if (occupied.Count > 0) inside++;
                            if (occupied.Values.Any(view => view.CombatPending)) fighting++;
                            Both(change);
                        }
                    }
                }
                older += bench.Dungeon.Core.ObserveOccupiedFloors().Values.Count(view => view.ChangedSince);
                bench.Observe(); twin.Observe();
                if (step % 25 == 0) bench.AssertSameExecution(twin);
            }
            bench.AssertSameExecution(twin);
            TestContext.WriteLine($"BUILD visits={bench.Admissions} finished={bench.Execution?.TerminalCount} inside={inside} inAFight={fighting} secondsOnAnOlderFloor={older}");
            foreach (var pair in done) TestContext.WriteLine($"  {pair.Key}: {pair.Value}");
            Assert.That(inside, Is.GreaterThan(15)); Assert.That(older, Is.GreaterThan(20));
        }

        // The floors as they are now serve admissions, the editor and the saving of both. Everything else has to ask the party.
        // A new use changes a number here and has to be thought about.
        [Test]
        public void H1FineOnlyAdmissionsAndTheEditorUseThePresentFloors()
        {
            string folder = Path.Combine(Application.dataPath, "_Project/Scripts/Gameplay/DungeonSpatial");
            int Uses(string file) => Regex.Matches(File.ReadAllText(Path.Combine(folder, file)), @"\bopenFloors\b").Count;
            Assert.That(Uses("FineDetachedForeground.cs"), Is.EqualTo(30), "Closing and reopening a floor are such uses too.");
            Assert.That(Uses("FineDetachedForeground.OccupiedRoot.cs"), Is.EqualTo(6));
            Assert.That(Uses("FineDetachedForeground.Running.cs"), Is.EqualTo(1));
            Assert.That(Uses("FineDetachedForeground.Monsters.cs"), Is.EqualTo(5), "Monsters on empty floors.");
            Assert.That(Directory.GetFiles(folder, "*.cs").Where(file => !Path.GetFileName(file).StartsWith("FineDetachedForeground", StringComparison.Ordinal))
                .Sum(file => Regex.Matches(File.ReadAllText(file), @"\bopenFloors\b").Count), Is.Zero);
        }
    }
}
#endif
