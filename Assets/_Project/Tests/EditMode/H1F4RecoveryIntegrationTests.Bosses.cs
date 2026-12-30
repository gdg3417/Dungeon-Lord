#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // The two bosses in the running dungeon (Monsterology, step 4): only a Large Chamber is a place for one, storage always is.
    public partial class H1F4RecoveryIntegrationTests
    {
        const string WarlordId = FormId + "hobgoblin_warlord", WightLordId = FormId + "wight_lord", HobgoblinId = FormId + "hobgoblin",
            TacticianId = FormId + "hobgoblin_tactician", WightId = FormId + "wight", SentinelId = FormId + "wight_sentinel";
        static readonly string[] BossResearch = { ProjectId + "hobgoblin", ProjectId + "hobgoblin_tactician", ProjectId + "hobgoblin_warlord",
            ProjectId + "wight", ProjectId + "wight_sentinel", ProjectId + "wight_reaper", ProjectId + "wight_lord" };

        // Entrance, a Large Chamber, exit, and the free room beside the way in the corner.
        static OccupiedRootBench ChamberBench(out string chamber, out string basic)
        {
            var bench = OccupiedRootBench.Build(single: true, learned: BossResearch);
            Spend(bench, 1000);
            basic = FirstRoom(bench);
            var build = new Builder(bench);
            build.Cut("entrance", basic); build.Cut(basic, "exit");
            build.Move(basic, 7, 5);
            build.Move(build.Fixed(FixedSpatialStructureKind.CompletionTerminal), 10, 0);
            build.Move(build.Fixed(FixedSpatialStructureKind.Entrance), 0, 0);
            chamber = build.Place(Chamber, 0, 3);
            build.Connect("entrance", chamber, basic);
            build.ExitBehind(basic, 8, 10);
            Build(bench, build.Steps);
            Spend(bench, 1000);
            return bench;
        }

        static double PaidBy(OccupiedRootBench bench, FineRoomContentIntent change)
        { double before = WalletOf(bench); Change(bench, change); return Math.Round(before - WalletOf(bench), 6); }

        static bool InStorage(OccupiedRootBench bench, string id) => bench.Dungeon.Placements.Single(item => item.AssignmentId == id).InCustody;

        // The chamber goes, whoever stands in it goes to storage. The way is entrance, free room, exit.
        static DungeonDraftCommand[] WithoutTheChamber(OccupiedRootBench bench, string chamber, string basic)
        {
            var build = new Builder(bench);
            build.Remove(chamber);
            build.Move(build.Fixed(FixedSpatialStructureKind.Entrance), 8, 1);
            build.Connect("entrance", basic);
            return build.Steps;
        }
        static DungeonDraftCommand[] AnotherChamber(OccupiedRootBench bench, string basic, out string chamber)
        {
            var build = new Builder(bench);
            build.Cut("entrance", basic);
            build.Move(build.Fixed(FixedSpatialStructureKind.Entrance), 0, 0);
            chamber = build.Place(Chamber, 0, 3);
            build.Connect("entrance", chamber, basic);
            return build.Steps;
        }

        // 165 and 195 mana, hired or grown into. Everywhere else it is refused with the reason, and nothing is paid.
        [TestCase("hobgoblin_warlord", "hobgoblin", 35, 110, 165)] [TestCase("wight_lord", "wight", 55, 115, 195)]
        [Timeout(600000)]
        public void H1FineABossIsHiredGrownIntoAndMovedOnlyInALargeChamber(string name, string through, int first, int second, int total)
        {
            string boss = FormId + name, before = FormId + through, kind = FormKind(name);
            var bench = ChamberBench(out string chamber, out string basic);
            string floor = bench.First;
            string RefusedHere(params FineRoomContentIntent[] changes)
            {
                double mana = WalletOf(bench); string reason = Refused(bench, changes);
                Assert.That(WalletOf(bench), Is.EqualTo(mana)); if (reason != null) AssertPlayerText(reason);
                return reason;
            }

            Assert.That(RefusedHere(BuyItems(bench, floor, Purchase(basic, MonsterCategory, boss, 9, 9))), Is.EqualTo(MonsterProgressionRules.BossRoom));
            Assert.That(PaidBy(bench, BuyItems(bench, floor, Purchase(chamber, MonsterCategory, boss, 6, 20))), Is.EqualTo(total));
            string hired = At(bench, floor, 6, 20);
            Assert.That((MonsterOf(bench, hired).ActiveProfile, MonsterOf(bench, hired).Health), Is.EqualTo((boss, MaximumHealth(boss, 1))));

            // Grown into where it stands. Not in the free room, and not in storage.
            Change(bench, BuyItems(bench, floor, Purchase(chamber, MonsterCategory, kind, 15, 20), Purchase(basic, MonsterCategory, kind, 9, 9), Purchase(basic, MonsterCategory, kind, 9, 3)));
            string grown = At(bench, floor, 15, 20), outside = At(bench, floor, 9, 9), stored = At(bench, floor, 9, 3);
            Change(bench, Store(bench, floor, stored));
            Spend(bench, 1000);
            Assert.That(PaidBy(bench, TakeClass(bench, floor, grown, kind, 1, null, boss)), Is.EqualTo(first + second), "It pays for the step it skips.");
            foreach (string id in new[] { hired, grown })
                Assert.That(MonsterOf(bench, id).Investment.Profiles.Select(paid => (paid.Id, paid.Mana)), Is.EquivalentTo(new[] { (before, (double)first), (boss, (double)second) }));
            Assert.That(RefusedHere(TakeClass(bench, floor, outside, kind, 1, null, boss)), Is.EqualTo(MonsterProgressionRules.BossRoom));
            Assert.That(RefusedHere(TakeClass(bench, floor, stored, kind, 1, null, boss)), Is.EqualTo(MonsterProgressionRules.BossStorage));
            Assert.That(PaidBy(bench, TakeClass(bench, floor, outside, kind, 1, null, before)), Is.EqualTo(first), "The form before it may be everywhere.");

            // Moved inside its room, not into the other one. In storage it is always right, and it comes out only into a Large Chamber.
            Change(bench, Shift(bench, floor, hired, 6, 26));
            var over = Store(bench, floor, hired); over.Redeployments = Back(bench, floor, hired, basic, 9, 9).Redeployments;
            Change(bench, Store(bench, floor, outside));
            Assert.That(RefusedHere(over), Is.EqualTo(MonsterProgressionRules.BossRoom));
            Change(bench, Store(bench, floor, hired));
            Assert.That((InStorage(bench, hired), MonsterOf(bench, hired).ActiveProfile), Is.EqualTo((true, boss)));
            Assert.That(RefusedHere(Back(bench, floor, hired, basic, 9, 9)), Is.EqualTo(MonsterProgressionRules.BossRoom));
            Change(bench, Back(bench, floor, hired, chamber, 6, 20));
            Assert.That(At(bench, floor, 6, 20), Is.EqualTo(hired));

            var terms = bench.Inputs.Monsters.Progression;
            double refund = terms.RetirementRefund(MonsterOf(bench, hired).Investment);
            Assert.That(refund, Is.EqualTo(total - .2 * (first + second)).Within(1e-9));
            Assert.That(PaidBy(bench, GiveUp(bench, floor, hired, kind, 1)), Is.EqualTo(-refund).Within(1e-6));
        }

        // Point 1 of the owner: the room of a boss is removed, the dungeon is saved and opened, and the boss goes into another Large Chamber.
        // With a party inside its own copy of the rooms counts, as it found them, so the fight goes on as in a dungeon where nothing was built.
        [TestCase(false)] [TestCase(true)] [Timeout(900000)]
        public void H1FineABossWhoseLargeChamberIsRemovedGoesToStorageAndIntoAnotherOne(bool partyInside)
        {
            var bench = ChamberBench(out string chamber, out string basic);
            string floor = bench.First;
            Change(bench, BuyItems(bench, floor, Purchase(chamber, MonsterCategory, WarlordId, 12, 12), Purchase(chamber, MonsterCategory, WightLordId, 9, 16),
                Purchase(chamber, LootCategory, Cache, 20, 25)));
            string warlord = At(bench, floor, 12, 12), wight = At(bench, floor, 9, 16);
            Spend(bench, 1000);
            OccupiedRootBench plain = null; int run = 0;
            if (partyInside)
            {
                plain = bench.Twin();
                Assert.That(bench.Admit() && plain.Admit(), Is.True);
                run = RunOf(OnlyParty(bench));
                for (int second = 0; !FightsOf(bench).Any(); second++) { Assert.That(second, Is.LessThan(120), "The fight starts."); bench.Observe(); plain.Observe(); }
            }

            Build(bench, WithoutTheChamber(bench, chamber, basic)); // Saves and opens again.
            Assert.That(FloorNow(bench).Layout.Rooms.Select(room => room.RoomInstanceId), Is.EqualTo(new[] { basic }));
            foreach (var (id, boss) in new[] { (warlord, WarlordId), (wight, WightLordId) })
                Assert.That((InStorage(bench, id), MonsterOf(bench, id).ActiveProfile), Is.EqualTo((true, boss)));
            Assert.That(Refused(bench, Back(bench, floor, warlord, basic, 9, 9)), Is.EqualTo(MonsterProgressionRules.BossRoom));
            Spend(bench, 1000);
            Build(bench, AnotherChamber(bench, basic, out string next));
            Assert.That(next, Is.Not.EqualTo(chamber));
            Change(bench, Back(bench, floor, warlord, next, 6, 20), Back(bench, floor, wight, next, 15, 20));
            Assert.That((At(bench, floor, 6, 20), At(bench, floor, 15, 20)), Is.EqualTo((warlord, wight)));

            if (partyInside)
            {
                Assert.That(Inside(bench, run), Is.True, "It is still in the old rooms.");
                for (int second = 0; Inside(bench, run); second++)
                {
                    Assert.That(second, Is.LessThan(600));
                    bench.Observe(); plain.Observe();
                    Assert.That(Inside(plain, run), Is.EqualTo(Inside(bench, run)));
                    if (Inside(bench, run)) Assert.That(MotionOf(Party(bench, run)).CanonicalProjection(), Is.EqualTo(MotionOf(Party(plain, run)).CanonicalProjection()), "second " + second);
                }
                CollectionAssert.AreEqual(plain.Coordinator().NativeContinuity.Achievements.Select(item => (item.Id, item.Count)),
                    bench.Coordinator().NativeContinuity.Achievements.Select(item => (item.Id, item.Count)), "What it did counts wherever it is now.");
            }
            Empty(bench);
            Assert.That(bench.Admit(), Is.True, "The next party comes into the new rooms.");
            for (int second = 0; second < 20; second++) bench.Observe();
        }

        // F3 again, with both bosses: a complete dungeon, saved and opened after every round of the fight, against one that never stops.
        // Both abilities were among what was saved, and the shared fight counted as often as there were fights.
        [Test, Timeout(900000)]
        public void H1FineAFightWithBothBossesIsTheSameWhenItIsReopenedAfterEveryRound()
        {
            var bench = ChamberBench(out string chamber, out _);
            string floor = bench.First;
            var buy = Roster(bench, floor);
            buy.Purchases = new[] { Purchase(chamber, MonsterCategory, WarlordId, 12, 12), Purchase(chamber, MonsterCategory, WightLordId, 9, 16),
                Purchase(chamber, MonsterCategory, HobgoblinId, 15, 12), Purchase(chamber, LootCategory, Cache, 20, 25) };
            buy.PurchaseLevels = new[] { 5, 5, 5, 0 };
            Spend(bench, 5000);
            Change(bench, buy);
            Change(bench, BuyItems(bench, floor, Purchase(chamber, MonsterCategory, Skeleton, 12, 16)));
            Change(bench, TakeClass(bench, floor, At(bench, floor, 12, 16), Skeleton, 1, null, SentinelId));
            string warlord = At(bench, floor, 12, 12), wight = At(bench, floor, 9, 16);
            Spend(bench, 1000);
            var saved = PlayAVisitReopenedAfterEveryRound(bench, out int rounds);
            var achievements = bench.Coordinator().NativeContinuity.Achievements.ToDictionary(item => item.Id, item => item.Count);
            TestContext.WriteLine("BOSSES rounds=" + rounds + " " + string.Join(" ", saved.Select(item => item.Key + "=" + item.Value).Concat(achievements.Select(item => item.Key + "=" + item.Value))));
            foreach (string id in new[] { warlord, wight }) TestContext.WriteLine(string.Join(",", MonsterOf(bench, id).LatestVisit.Numbers));
            Assert.That(saved.Keys, Is.SupersetOf(new[] { "ability.rallying_order", "ability.dread_presence" }));
            Assert.That(MonsterOf(bench, warlord).LatestVisit.Helps, Is.Positive); Assert.That(MonsterOf(bench, wight).LatestVisit.Helps, Is.Positive);
            Assert.That(achievements["achievement.hobgoblin.shared_fights"], Is.InRange(1, 2), "Once in a fight, and one party has few of them.");
        }

        // D185: what the resilience of a badly hurt Reaper has saved is counted once, also when the dungeon is opened again every second.
        [Test, Timeout(900000)]
        public void H1FineTheDamageThatAWightClassPreventsIsCountedOnce()
        {
            const string reaper = FormId + "wight_reaper", deed = "achievement.wight.damage_prevented";
            var bench = OccupiedRootBench.Build(single: true, learned: BossResearch);
            Spend(bench, 1000);
            string room = FirstRoom(bench), floor = bench.First;
            Change(bench, BuyItems(bench, floor, Purchase(room, MonsterCategory, Skeleton, 9, 12), Purchase(room, LootCategory, Cache, 16, 16)));
            string id = At(bench, floor, 9, 12);
            Change(bench, TakeClass(bench, floor, id, Skeleton, 1, null, reaper));
            int hurt = (int)(MaximumHealth(reaper, 1) * .4), prevented = 0;
            var twin = bench.Twin();
            for (int visit = 0; visit < 12 && prevented == 0; visit++)
            {
                foreach (var one in new[] { bench, twin })
                {
                    ChangeMonsters(one, monsters => { var record = monsters.Records.Single(item => item.AssignmentId == id); record.Health = hurt; record.RevivalRequired = false; return monsters; });
                    Assert.That(one.Admit(), Is.True);
                }
                int run = RunOf(OnlyParty(bench));
                for (int second = 0; Inside(bench, run); second++) { Assert.That(second, Is.LessThan(300)); bench.Observe(); twin.Observe(); }
                bench.AssertSameExecution(twin);
                prevented += MonsterOf(bench, id).LatestVisit.Prevented;
                Assert.That(bench.Coordinator().NativeContinuity.Achievements.Where(item => item.Id == deed).Sum(item => item.Count), Is.EqualTo(prevented), "visit " + visit);
                Empty(bench); Empty(twin);
            }
            TestContext.WriteLine("PREVENTED " + prevented);
            Assert.That(prevented, Is.Positive);
        }

        // Research of a boss: the form, one of its classes, and the deed. One less is not enough.
        [TestCase("hobgoblin_warlord", "achievement.hobgoblin.shared_fights", 15, "hobgoblin", "hobgoblin_tactician")]
        [TestCase("wight_lord", "achievement.wight.damage_prevented", 50, "wight", "wight_sentinel")]
        [TestCase("wight_lord", "achievement.wight.damage_prevented", 50, "wight", "wight_reaper")]
        public void H1FineResearchOfABossNeedsTheFormAClassAndTheDeed(string boss, string deed, int needed, string form, string part)
        {
            var project = OccupiedRootBench.Build(single: true).Inputs.ResearchProjects.Projects.Single(item => item.Id == ProjectId + boss);
            Assert.That(project.Goal, Is.EqualTo(((ValueTuple<string, int>?)(deed, needed))));
            bool Ready(int count, params string[] claimed) => project.MeetsPrerequisites(new SaveData {
                completedResearch = new CompletedResearchState { ProjectIds = claimed.Select(name => ProjectId + name).ToArray() },
                monsterContinuity = new MonsterContinuityState(Array.Empty<MonsterContinuityRecord>(), true, true,
                    count == 0 ? Array.Empty<MonsterAchievement>() : new[] { new MonsterAchievement(deed, count) }) });
            Assert.That(Ready(needed, form, part), Is.True);
            foreach (int count in new[] { 0, needed - 1 }) Assert.That(Ready(count, form, part), Is.False, "count " + count);
            Assert.That(Ready(needed, form), Is.False); Assert.That(Ready(needed, part), Is.False); Assert.That(Ready(needed), Is.False);
            Assert.That(Ready(needed, form, "bugbear_crusher"), Is.False, "A class of another form.");
        }
    }
}
#endif
