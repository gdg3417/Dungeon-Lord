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
            GoblinCrossbowman = "combat.profile.monster.crossbowman", CrossbowmanProject = "research.project.crossbowman",
            ArcherProject = "research.project.goblin_archer", RogueProject = "research.project.goblin_rogue";

        static FineRoomRosterIntent TakeClass(OccupiedRootBench bench, string floor, string id, string option, int level, string from, string to)
        {
            var intent = Roster(bench, floor);
            intent.Classes = new[] { new FineClassChange { AssignmentId = id, OptionId = option, Level = level, FromProfile = from, Profile = to } };
            return intent;
        }

        // The highest level without any research for levels.
        const int FirstLevelLimit = 5;

        // The three limits open one after the other. Hiring at a level costs what raising to it costs, however it is done.
        [TestCase(0, 5, new int[0])] [TestCase(1, 10, new[] { 5 })] [TestCase(2, 15, new[] { 5 })] [TestCase(3, 20, new[] { 5, 10 })]
        [Timeout(600000)]
        public void H1FineMonstersReachTheLevelThatResearchHasOpened(int researched, int limit, int[] steps)
        {
            string[] tiers = { "research.project.monster_level_i", "research.project.monster_level_ii", "research.project.monster_level_iii" };
            var bench = OccupiedRootBench.Build(single: true, learned: tiers.Take(researched).ToArray());
            Spend(bench, 900);
            var projects = bench.Inputs.ResearchProjects;
            var known = OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).completedResearch;
            Assert.That((projects.MonsterLevelLimit(known), projects.NextMonsterLevelProject(known)?.Id), Is.EqualTo((limit, tiers.Skip(researched).FirstOrDefault())));
            CollectionAssert.AreEqual(steps, projects.MonsterLevelSteps(known));
            if (researched == 1) Assert.That(projects.MonsterLevelLimit(new CompletedResearchState { ProjectIds = tiers.Skip(1).ToArray() }), Is.EqualTo(FirstLevelLimit), "Not without the first.");

            string room = FirstRoom(bench), floor = bench.First;
            var terms = bench.Inputs.Monsters.Progression;
            Assert.That(bench.Acquisition.TryPrice(MonsterCategory, Goblin, out double price), Is.True);
            FineRoomRosterIntent Hire(int x, int level)
            {
                var intent = Roster(bench, floor);
                intent.Purchases = new[] { Purchase(room, MonsterCategory, Goblin, x, 0) }; intent.PurchaseLevels = new[] { level };
                return intent;
            }
            string beyond = limit < terms.MaximumLevel ? FineNativeRoomContent.LevelResearchNeededReason : null;
            if (beyond != null) { Assert.That(Refused(bench, Hire(0, limit + 1)), Is.EqualTo(beyond)); AssertPlayerText(beyond); }
            double before = WalletOf(bench);
            Change(bench, Hire(0, limit));
            Assert.That(before - WalletOf(bench), Is.EqualTo(price + terms.ProgressionMana(1, limit)).Within(1e-9));
            Change(bench, Hire(5, 1));
            string hired = At(bench, floor, 0, 0), raised = At(bench, floor, 5, 0);
            before = WalletOf(bench);
            int level = 1;
            foreach (int step in steps.Reverse().Append(1))
                while (level + step <= limit) { Change(bench, Raise(bench, floor, raised, Goblin, level, level + step)); level += step; }
            Assert.That(before - WalletOf(bench), Is.EqualTo(terms.ProgressionMana(1, limit)).Within(1e-9));
            var one = MonsterOf(bench, hired); var other = MonsterOf(bench, raised);
            Assert.That((one.Level, one.Health), Is.EqualTo((limit, MaximumHealth(Goblin, limit)))); Assert.That((other.Level, other.Health), Is.EqualTo((one.Level, one.Health)));
            Assert.That(terms.RetirementRefund(other.Investment), Is.EqualTo(terms.RetirementRefund(one.Investment)));
            Assert.That(Refused(bench, Raise(bench, floor, raised, Goblin, limit, limit + 1)), Is.EqualTo(beyond ?? MonsterProgressionRules.LevelCap));
        }

        // An advanced class needs its research, and the research needs what the monsters have done.
        [Test, Timeout(600000)]
        public void H1FineAnAdvancedClassIsResearchedByDeedsPaidInPartsAndFights()
        {
            var bench = OccupiedRootBench.Build(single: true, learned: new[] { ArcherProject, CrossbowmanProject });
            var project = bench.Inputs.ResearchProjects.Projects.Single(item => item.Id == CrossbowmanProject);
            Assert.That((project.Goal, project.PrerequisiteProjectId), Is.EqualTo(((ValueTuple<string, int>?)("achievement.goblin_archer.damaging_hits", 30), ArcherProject)));
            foreach (int count in new[] { 0, 29, 30 })
                Assert.That(project.MeetsPrerequisites(new SaveData { completedResearch = new CompletedResearchState { ProjectIds = new[] { ArcherProject } },
                    monsterContinuity = new MonsterContinuityState(Array.Empty<MonsterContinuityRecord>(), true, true,
                        count == 0 ? Array.Empty<MonsterAchievement>() : new[] { new MonsterAchievement(project.Goal.Value.Id, count) }) }), Is.EqualTo(count == 30), "count " + count);

            Spend(bench, 900);
            string room = FirstRoom(bench), floor = bench.First;
            Change(bench, BuyItems(bench, floor, Purchase(room, MonsterCategory, Goblin, 9, 12), Purchase(room, LootCategory, Cache, 16, 16)));
            string goblin = At(bench, floor, 9, 12);
            double Paid(FineRoomRosterIntent change) { double before = WalletOf(bench); Change(bench, change); return Math.Round(before - WalletOf(bench), 6); }
            Assert.That(Paid(TakeClass(bench, floor, goblin, Goblin, 1, null, GoblinCrossbowman)), Is.EqualTo(12 + 24));
            Assert.That(MonsterOf(bench, goblin).Investment.Profiles.Select(paid => (paid.Id, paid.Mana)), Is.EquivalentTo(new[] { (GoblinArcher, 12d), (GoblinCrossbowman, 24d) }));
            Assert.That(Paid(TakeClass(bench, floor, goblin, Goblin, 1, GoblinCrossbowman, GoblinArcher)), Is.EqualTo(3));
            Assert.That(Paid(TakeClass(bench, floor, goblin, Goblin, 1, GoblinArcher, GoblinCrossbowman)), Is.EqualTo(6));

            // One strong shot in the whole visit at most, whatever is saved and opened again.
            Assert.That(bench.Admit(), Is.True);
            int run = RunOf(OnlyParty(bench));
            for (int second = 0; Inside(bench, run); second++) { Assert.That(second, Is.LessThan(300)); bench.Observe(); bench.Save(); }
            var visit = MonsterOf(bench, goblin).LatestVisit;
            TestContext.WriteLine(string.Join(",", visit.Numbers));
            Assert.That(visit.Visit, Is.EqualTo(run)); Assert.That(visit.Attacks, Is.Positive);
            Assert.That(visit.Helps, Is.EqualTo(1)); Assert.That(visit.ExtraDamage, Is.Positive);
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
            const string warrior = "combat.profile.monster.skeleton_warrior";
            var bench = OccupiedRootBench.Build(single: true, learned: new[] { ArcherProject, "research.project.skeleton_warrior" });
            Spend(bench, 900);
            string room = FirstRoom(bench), floor = bench.First;
            Change(bench, BuyItems(bench, floor, Purchase(room, MonsterCategory, Goblin, 9, 12), Purchase(room, MonsterCategory, Skeleton, 12, 12), Purchase(room, LootCategory, Cache, 16, 16)));
            string archer = At(bench, floor, 9, 12), bones = At(bench, floor, 12, 12);
            Change(bench, TakeClass(bench, floor, archer, Goblin, 1, null, GoblinArcher));
            Change(bench, TakeClass(bench, floor, bones, Skeleton, 1, null, warrior));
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
            var fought = MonsterOf(bench, bones).LatestVisit;
            TestContext.WriteLine("hits " + Count(hits) + " (sold at " + atSale + ") survived " + Count(survived) + " | " + string.Join(",", fought.Numbers));
            Assert.That(fought.Visit, Is.EqualTo(run));
            Assert.That(fought.Received, Is.Positive);
            Assert.That(Count(survived), Is.InRange(1, fought.Received));
            // It may stand again by now, so its health does not tell whether it fell.
            if (fought.Received < MaximumHealth(warrior, 1)) Assert.That(Count(survived), Is.EqualTo(fought.Received));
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
