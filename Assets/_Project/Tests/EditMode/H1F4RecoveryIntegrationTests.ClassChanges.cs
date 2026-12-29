#if UNITY_EDITOR
using System;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // The classes of the monsters in the running dungeon (Monsterology, step 2): bought, fought with, refused and refunded.
    public partial class H1F4RecoveryIntegrationTests
    {
        const string GoblinRogue = "combat.profile.monster.goblin_rogue",
            ArcherProject = "research.project.goblin_archer", RogueProject = "research.project.goblin_rogue";

        static FineRoomRosterIntent TakeClass(OccupiedRootBench bench, string floor, string id, string option, int level, string from, string to)
        {
            var intent = Roster(bench, floor);
            intent.Classes = new[] { new FineClassChange { AssignmentId = id, OptionId = option, Level = level, FromProfile = from, Profile = to } };
            return intent;
        }

        static int MaximumHealth(string profile, int level)
        {
            Assert.That(MonsterProgressionRules.Load().TryGetStats(profile, level, out var stats), Is.True);
            return stats.MaxHealth;
        }

        // `Change` saves and opens the dungeon again after every step.
        [Test, Timeout(600000)]
        public void H1FineAClassIsPaidSavedFoughtWithAndRefunded()
        {
            var bench = OccupiedRootBench.Build(single: true, learned: new[] { ArcherProject, RogueProject });
            Spend(bench, 900);
            string room = FirstRoom(bench), floor = bench.First;
            Change(bench, BuyItems(bench, floor, Purchase(room, MonsterCategory, Goblin, 9, 12), Purchase(room, LootCategory, Cache, 16, 16)));
            string goblin = At(bench, floor, 9, 12);
            double Paid(FineRoomRosterIntent change) { double before = WalletOf(bench); Change(bench, change); return Math.Round(before - WalletOf(bench), 6); }

            Assert.That(Paid(TakeClass(bench, floor, goblin, Goblin, 1, null, GoblinArcher)), Is.EqualTo(12));
            var monster = MonsterOf(bench, goblin);
            Assert.That((monster.ActiveProfile, monster.Health, monster.Level), Is.EqualTo((GoblinArcher, MaximumHealth(GoblinArcher, 1), 1)));
            Assert.That(At(bench, floor, 9, 12), Is.EqualTo(goblin), "It keeps its place.");
            Assert.That(Paid(Raise(bench, floor, goblin, Goblin, 1, 2)), Is.EqualTo(2), "A level costs the same.");
            Assert.That(MonsterOf(bench, goblin).Health, Is.EqualTo(MaximumHealth(GoblinArcher, 2)));
            Assert.That(Paid(TakeClass(bench, floor, goblin, Goblin, 2, GoblinArcher, GoblinRogue)), Is.EqualTo(12));
            Assert.That(Paid(TakeClass(bench, floor, goblin, Goblin, 2, GoblinRogue, GoblinArcher)), Is.EqualTo(3), "Only the fee.");

            // It fights as what it is, and leaves the visit as that.
            Assert.That(bench.Admit(), Is.True);
            int run = RunOf(OnlyParty(bench));
            Assert.That(CopyHealth(Party(bench, run), goblin), Is.EqualTo(MaximumHealth(GoblinArcher, 2)));
            for (int second = 0; Inside(bench, run); second++) { Assert.That(second, Is.LessThan(300)); bench.Observe(); bench.Save(); }
            Empty(bench);
            monster = MonsterOf(bench, goblin);
            Assert.That(monster.ActiveProfile, Is.EqualTo(GoblinArcher)); Assert.That(monster.Health, Is.InRange(0, MaximumHealth(GoblinArcher, 2)));

            // In storage it can change as well, and it takes its class along.
            Spend(bench, 900);
            Change(bench, Store(bench, floor, goblin));
            Assert.That(Paid(TakeClass(bench, floor, goblin, Goblin, 2, GoblinArcher, GoblinRogue)), Is.EqualTo(3));

            double wallet = WalletOf(bench), refund = MonsterProgressionRules.Load().RetirementRefund(MonsterOf(bench, goblin).Investment);
            Assert.That(bench.Acquisition.TryPrice(MonsterCategory, Goblin, out double price), Is.True);
            Assert.That(refund, Is.EqualTo(price + (double)(.8m * (2 + 24))).Within(1e-9), "80 percent of the level and of both classes, and nothing for the fees.");
            Change(bench, GiveUp(bench, floor, goblin, Goblin, 2));
            Assert.That(WalletOf(bench), Is.EqualTo(wallet + refund).Within(1e-9));
        }

        // What the monsters do is remembered and counted, and none of it is lost or counted twice by saving and opening.
        [Test, Timeout(600000)]
        public void H1FineTheLatestVisitAndTheAchievementsFollowTheFight([Values(false, true)] bool sold)
        {
            const string warrior = "combat.profile.monster.skeleton_warrior", shaman = "combat.profile.monster.goblin_shaman";
            var bench = OccupiedRootBench.Build(single: true, learned: new[] { ArcherProject, "research.project.skeleton_warrior", "research.project.goblin_shaman" });
            Spend(bench, 900);
            string room = FirstRoom(bench), floor = bench.First;
            Change(bench, BuyItems(bench, floor, Purchase(room, MonsterCategory, Goblin, 9, 12), Purchase(room, MonsterCategory, Skeleton, 12, 12),
                Purchase(room, MonsterCategory, Goblin, 9, 15), Purchase(room, LootCategory, Cache, 16, 16)));
            string archer = At(bench, floor, 9, 12), bones = At(bench, floor, 12, 12), helper = At(bench, floor, 9, 15);
            Change(bench, TakeClass(bench, floor, archer, Goblin, 1, null, GoblinArcher));
            Change(bench, TakeClass(bench, floor, bones, Skeleton, 1, null, warrior));
            Change(bench, TakeClass(bench, floor, helper, Goblin, 1, null, shaman));
            Assert.That(MonsterOf(bench, archer).LatestVisit, Is.Null);
            int Count(string id) => bench.Coordinator().NativeContinuity.Achievements.SingleOrDefault(item => item.Id == id).Count;
            const string hits = "achievement.goblin_archer.damaging_hits", survived = "achievement.skeleton_warrior.damage_survived";

            Assert.That(bench.Admit(), Is.True);
            int run = RunOf(OnlyParty(bench)), atSale = -1;
            for (int second = 0; Inside(bench, run); second++)
            {
                Assert.That(second, Is.LessThan(300)); bench.Observe();
                if (sold && atSale < 0 && Count(hits) > 0)
                {
                    Change(bench, GiveUp(bench, floor, archer, Goblin, 1));
                    atSale = Count(hits);
                }
                else bench.Save();
            }
            Empty(bench);
            MonsterVisit fought = MonsterOf(bench, bones).LatestVisit, helped = MonsterOf(bench, helper).LatestVisit;
            TestContext.WriteLine("hits " + Count(hits) + " (sold at " + atSale + ") survived " + Count(survived) + " | " + string.Join(",", fought.Numbers) + " | " + string.Join(",", helped.Numbers));
            Assert.That(fought.Visit, Is.EqualTo(run)); Assert.That(helped.Visit, Is.EqualTo(run));
            Assert.That(fought.Received, Is.Positive);
            Assert.That(Count(survived), Is.InRange(1, fought.Received));
            if (MonsterOf(bench, bones).Health > 0) Assert.That(Count(survived), Is.EqualTo(fought.Received));
            else Assert.That(Count(survived), Is.LessThan(fought.Received), "Not the hit that defeated it.");
            if (sold) { Assert.That(atSale, Is.Positive); Assert.That(Count(hits), Is.GreaterThan(atSale), "The visitors still meet it."); return; }
            var shot = MonsterOf(bench, archer).LatestVisit;
            Assert.That(shot.Attacks, Is.Positive); Assert.That(Count(hits), Is.InRange(1, shot.Attacks)); Assert.That(shot.Dealt, Is.GreaterThanOrEqualTo(Count(hits)));

            // The next visit begins anew. What was counted stays.
            int before = Count(hits);
            Spend(bench, 900);
            Assert.That(bench.Admit(), Is.True);
            run = RunOf(OnlyParty(bench));
            for (int second = 0; Inside(bench, run); second++) { Assert.That(second, Is.LessThan(300)); bench.Observe(); bench.Save(); }
            Assert.That(MonsterOf(bench, archer).LatestVisit.Visit, Is.InRange(run - 1, run));
            Assert.That(Count(hits), Is.GreaterThanOrEqualTo(before));
        }

        [Test, Timeout(600000)]
        public void H1FineAClassThatCannotBeTakenIsRefusedClearlyAndCostsNothing()
        {
            var bench = OccupiedRootBench.Build(single: true, learned: new[] { ArcherProject });
            Spend(bench, 900);
            string room = FirstRoom(bench), floor = bench.First;
            Change(bench, BuyItems(bench, floor, Purchase(room, MonsterCategory, Goblin, 9, 12), Purchase(room, LootCategory, Cache, 16, 16)));
            string goblin = At(bench, floor, 9, 12);
            string Try(int level, string from, string to, string option = null) =>
                Refused(bench, TakeClass(bench, floor, goblin, option ?? Goblin, level, from, to));

            Assert.That(Try(1, null, GoblinArcher), Is.Null);
            Assert.That(Try(1, null, GoblinRogue), Is.EqualTo(FineNativeRoomContent.ResearchNeededReason));
            AssertPlayerText(FineNativeRoomContent.ResearchNeededReason);
            // What the player saw is not true any more: another level, another class, another monster.
            Assert.That(Try(2, null, GoblinArcher), Is.EqualTo(TransactionalDungeonDraft.StaleReason));
            Assert.That(Try(1, GoblinRogue, GoblinArcher), Is.EqualTo(TransactionalDungeonDraft.StaleReason));
            Assert.That(Try(1, null, GoblinArcher, Skeleton), Is.EqualTo(TransactionalDungeonDraft.StaleReason));
            Assert.That(Refused(bench, TakeClass(bench, floor, "nobody", Goblin, 1, null, GoblinArcher)), Is.EqualTo(TransactionalDungeonDraft.StaleReason));

            // A party that can still meet it keeps it as it is. The panel shows the same monsters.
            Assert.That(bench.Dungeon.Core.ObserveMonstersStillMet(), Is.Empty);
            Assert.That(bench.Admit(), Is.True);
            int run = RunOf(OnlyParty(bench));
            Assert.That(Try(1, null, GoblinArcher), Is.EqualTo(MonsterCapturedObligations.Blocked));
            for (int second = 0; Inside(bench, run); second++)
            {
                Assert.That(second, Is.LessThan(300)); bench.Observe();
                var record = MonsterOf(bench, goblin);
                Assert.That(Refused(bench, TakeClass(bench, floor, goblin, Goblin, 1, null, GoblinArcher)) == MonsterCapturedObligations.Blocked,
                    Is.EqualTo(bench.Dungeon.Core.ObserveMonstersStillMet().Contains(goblin)), "second " + second + " health " + record.Health);
            }
            Empty(bench);
            Assert.That(bench.Dungeon.Core.ObserveMonstersStillMet(), Is.Empty);

            Spend(bench, 1);
            string reason = Try(1, null, GoblinArcher);
            Assert.That(reason, Is.Not.Null.And.Not.EqualTo(MonsterCapturedObligations.Blocked)); AssertPlayerText(reason);
            Assert.That(WalletOf(bench), Is.EqualTo(1)); Assert.That(MonsterOf(bench, goblin).ActiveProfile, Is.Null);
        }

        // A change of class has its own exact form in the bytes of an action.
        [Test]
        public void H1FineAChangeOfClassHasOneExactForm()
        {
            var bench = OccupiedRootBench.Build();
            string goblin = At(bench, bench.Second, 0, 0);
            var change = TakeClass(bench, bench.Second, goblin, Goblin, 1, null, GoblinArcher);
            byte[] bytes = Journal(bench, bench.Dungeon.Layout(), change.Command(1));
            CollectionAssert.AreEqual(bytes, DungeonDraftFormat.Encode(DungeonDraftFormat.Parse(bytes)));
            Assert.That(((FineRoomRosterIntent)DungeonDraftFormat.Parse(bytes).Commands.Single().FineRoomContent).Classes.Single().Profile, Is.EqualTo(GoblinArcher));
            foreach (var broken in new[] { TakeClass(bench, bench.Second, "", Goblin, 1, null, GoblinArcher), TakeClass(bench, bench.Second, goblin, "", 1, null, GoblinArcher),
                TakeClass(bench, bench.Second, goblin, Goblin, 0, null, GoblinArcher), TakeClass(bench, bench.Second, goblin, Goblin, 1, null, ""),
                TakeClass(bench, bench.Second, goblin, Goblin, 1, GoblinArcher, GoblinArcher) })
                Assert.That(broken.HasExactPayload, Is.False, JsonUtility.ToJson(broken));
        }
    }
}
#endif
