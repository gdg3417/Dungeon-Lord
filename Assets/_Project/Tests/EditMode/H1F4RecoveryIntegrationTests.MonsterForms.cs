#if UNITY_EDITOR
using System;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // The stronger forms of the monsters in the running dungeon (Monsterology, step 4): hired, grown into, fought with and refused.
    public partial class H1F4RecoveryIntegrationTests
    {
        const string FormId = "combat.profile.monster.", ProjectId = "research.project.";
        static string FormKind(string name) => name.StartsWith("wight") ? Skeleton : name == "ghoul" ? Zombie : Goblin;

        // Hired directly at level 3, and grown into as a second monster of the same level. Both cost the same, are worth the same, and
        // are the same after closing the game. Then they fight as what they are.
        [TestCase("hobgoblin", 35)] [TestCase("bugbear", 40)] [TestCase("wight", 55)] [TestCase("ghoul", 45)]
        [Timeout(600000)]
        public void H1FineAFormIsHiredDirectlyOrGrownIntoForTheSamePrice(string name, int formMana)
        {
            string form = FormId + name, kind = FormKind(name);
            var bench = OccupiedRootBench.Build(single: true, learned: new[] { ZombieProject, ProjectId + name });
            Spend(bench, 900);
            string room = FirstRoom(bench), floor = bench.First;
            var terms = bench.Inputs.Monsters.Progression;
            Assert.That(bench.Acquisition.TryPrice(MonsterCategory, kind, out double price), Is.True);
            double Paid(FineRoomContentIntent change) { double before = WalletOf(bench); Change(bench, change); return Math.Round(before - WalletOf(bench), 6); }
            FineRoomRosterIntent Hire(string option, int x, int y, int level)
            {
                var intent = Roster(bench, floor);
                intent.Purchases = new[] { Purchase(room, MonsterCategory, option, x, y) }; intent.PurchaseLevels = new[] { level };
                return intent;
            }

            Change(bench, BuyItems(bench, floor, Purchase(room, LootCategory, Cache, 16, 16)));
            // Without a chosen level it starts at the first one.
            Assert.That(Paid(BuyItems(bench, floor, Purchase(room, MonsterCategory, form, 4, 14))), Is.EqualTo(price + formMana));
            Assert.That((MonsterOf(bench, At(bench, floor, 4, 14)).ActiveProfile, MonsterOf(bench, At(bench, floor, 4, 14)).Level), Is.EqualTo((form, 1)));
            Change(bench, GiveUp(bench, floor, At(bench, floor, 4, 14), kind, 1)); // The room has space for two.
            Assert.That(Paid(Hire(form, 9, 12, 3)), Is.EqualTo(price + formMana + terms.ProgressionMana(1, 3)));
            Assert.That(Paid(Hire(kind, 12, 9, 3)), Is.EqualTo(price + terms.ProgressionMana(1, 3)));
            string hired = At(bench, floor, 9, 12), grown = At(bench, floor, 12, 9);
            Assert.That(Paid(TakeClass(bench, floor, grown, kind, 3, null, form)), Is.EqualTo(formMana));
            foreach (string id in new[] { hired, grown })
            {
                var monster = MonsterOf(bench, id);
                Assert.That((monster.ActiveProfile, monster.Level, monster.Health), Is.EqualTo((form, 3, MaximumHealth(form, 3))));
                Assert.That(monster.Investment.Profiles.Select(paid => (paid.Id, paid.Mana)), Is.EqualTo(new[] { (form, (double)formMana) }));
                Assert.That(terms.RetirementRefund(monster.Investment), Is.EqualTo(price + (double)(.8m * (decimal)(formMana + terms.ProgressionMana(1, 3)))).Within(1e-9));
                Assert.That(MonsterContinuity.Owned(bench.Live.Validation.State).Single(item => item.Id == id).Option, Is.EqualTo(kind), "It stands in the room as its kind.");
            }
            // No way back, and nothing beside it.
            foreach (string other in terms.ClassesOf(kind).Where(id => !terms.CanBecome(kind, form, id) && id != form))
                Assert.That(Refused(bench, TakeClass(bench, floor, hired, kind, 3, form, other)), Is.Not.Null, other);

            Spend(bench, 900);
            Assert.That(bench.Admit(), Is.True);
            int run = RunOf(OnlyParty(bench));
            for (int second = 0; Inside(bench, run); second++) { Assert.That(second, Is.LessThan(300)); bench.Observe(); bench.Save(); }
            Empty(bench);
            var visits = new[] { hired, grown }.Select(id => MonsterOf(bench, id)).ToArray();
            Assert.That(visits.All(monster => monster.ActiveProfile == form), Is.True);
            Assert.That(visits.Any(monster => monster.LatestVisit?.Attacks > 0), Is.True, "It fought.");

            Spend(bench, 100);
            double refund = terms.RetirementRefund(MonsterOf(bench, hired).Investment);
            Assert.That(Paid(GiveUp(bench, floor, hired, kind, 3)), Is.EqualTo(-refund).Within(1e-6));
        }

        // The classes of the forms: through the form for both prices, and between the two of the Wight for the class once and then the fee.
        [Test, Timeout(600000)]
        public void H1FineTheClassesOfTheFormsArePaidInPartsAndSaved()
        {
            string[] names = { "hobgoblin", "hobgoblin_tactician", "bugbear", "bugbear_crusher", "wight", "wight_sentinel", "wight_reaper" };
            var bench = OccupiedRootBench.Build(single: true, learned: names.Select(name => ProjectId + name).Append(ArcherProject).ToArray());
            Spend(bench, 900);
            string room = FirstRoom(bench), floor = bench.First;
            Change(bench, BuyItems(bench, floor, Purchase(room, MonsterCategory, Goblin, 3, 3), Purchase(room, MonsterCategory, Goblin, 9, 3)));
            string archer = At(bench, floor, 3, 3), brute = At(bench, floor, 9, 3);
            double Take(string id, string kind, string from, string to)
            {
                double before = WalletOf(bench);
                Change(bench, TakeClass(bench, floor, id, kind, 1, from == null ? null : FormId + from, FormId + to));
                Assert.That((MonsterOf(bench, id).ActiveProfile, MonsterOf(bench, id).Health), Is.EqualTo((FormId + to, MaximumHealth(FormId + to, 1))));
                return Math.Round(before - WalletOf(bench), 6);
            }
            Assert.That(Take(archer, Goblin, null, "goblin_archer"), Is.EqualTo(12));
            Assert.That(Take(archer, Goblin, "goblin_archer", "hobgoblin"), Is.EqualTo(35));
            Assert.That(Take(archer, Goblin, "hobgoblin", "hobgoblin_tactician"), Is.EqualTo(22));
            Assert.That(MonsterOf(bench, archer).Investment.Profiles.Count, Is.EqualTo(3), "The Archer rests and stays paid.");
            Assert.That(Take(brute, Goblin, null, "bugbear_crusher"), Is.EqualTo(40 + 24));
            // The room has space for two. One in storage can grow as well.
            Change(bench, Store(bench, floor, brute));
            Change(bench, BuyItems(bench, floor, Purchase(room, MonsterCategory, Skeleton, 3, 9)));
            string bones = At(bench, floor, 3, 9);
            Change(bench, Store(bench, floor, bones));
            Assert.That(Take(bones, Skeleton, null, "wight_sentinel"), Is.EqualTo(55 + 25));
            Assert.That(Take(bones, Skeleton, "wight_sentinel", "wight_reaper"), Is.EqualTo(25));
            Assert.That(Take(bones, Skeleton, "wight_reaper", "wight_sentinel"), Is.EqualTo(7), "Only the fee.");
            Assert.That(Refused(bench, TakeClass(bench, floor, archer, Goblin, 1, FormId + "hobgoblin_tactician", GoblinArcher)), Is.Not.Null);
            Assert.That(Refused(bench, TakeClass(bench, floor, archer, Goblin, 1, FormId + "hobgoblin_tactician", FormId + "bugbear")), Is.Not.Null);
        }

        // Nothing is hired that is not researched, that is no form, or that the mana does not allow.
        [Test, Timeout(600000)]
        public void H1FineAFormThatCannotBeHiredIsRefusedClearlyAndCostsNothing()
        {
            var bench = OccupiedRootBench.Build(single: true, learned: new[] { ProjectId + "hobgoblin", ProjectId + "ghoul", ProjectId + "goblin_archer" });
            Spend(bench, 900);
            string room = FirstRoom(bench), floor = bench.First;
            string Try(string option, int level = 0)
            {
                if (level == 0) return Refused(bench, BuyItems(bench, floor, Purchase(room, MonsterCategory, option, 9, 9)));
                var intent = Roster(bench, floor);
                intent.Purchases = new[] { Purchase(room, MonsterCategory, option, 9, 9) }; intent.PurchaseLevels = new[] { level };
                return Refused(bench, intent);
            }
            Assert.That(Try(FormId + "hobgoblin"), Is.Null);
            Assert.That(Try(FormId + "hobgoblin", FirstLevelLimit), Is.Null);
            Assert.That(Try(FormId + "hobgoblin", FirstLevelLimit + 1), Is.EqualTo(FineNativeRoomContent.LevelResearchNeededReason));
            Assert.That(Try(FormId + "bugbear"), Is.EqualTo(FineNativeRoomContent.ResearchNeededReason));
            Assert.That(Try(FormId + "ghoul"), Is.EqualTo(FineNativeRoomContent.ResearchNeededReason), "The Zombie itself is not known.");
            foreach (string wrong in new[] { GoblinArcher, FormId + "hobgoblin_tactician", FormId + "hobgoblin_warlord", FormId + "nobody" })
                Assert.That(Try(wrong), Is.Not.Null, wrong);

            Assert.That(bench.Acquisition.TryPrice(MonsterCategory, Goblin, out double price), Is.True);
            Spend(bench, price + 34);
            string reason = Try(FormId + "hobgoblin");
            Assert.That(reason, Is.Not.Null); AssertPlayerText(reason);
            Assert.That(WalletOf(bench), Is.EqualTo(price + 34));
            Assert.That(bench.Coordinator().NativeContinuity.Records.Count, Is.Zero);
        }

        // "Any two of four" and "both of two": one is not enough, and the same one twice is one.
        [Test]
        public void H1FineResearchOfAFormNeedsDifferentClassesFirst()
        {
            var catalog = OccupiedRootBench.Build(single: true).Inputs.ResearchProjects;
            bool Ready(string project, params string[] claimed) => catalog.Projects.Single(item => item.Id == ProjectId + project).MeetsPrerequisites(
                new SaveData { completedResearch = new CompletedResearchState { ProjectIds = claimed.Select(name => ProjectId + name).ToArray() } });
            string[] goblins = { "goblin_archer", "goblin_spearman", "goblin_rogue", "goblin_shaman" };
            foreach (string form in new[] { "hobgoblin", "bugbear" })
            {
                Assert.That(Ready(form), Is.False);
                foreach (string one in goblins)
                {
                    Assert.That(Ready(form, one), Is.False, one); Assert.That(Ready(form, one, one), Is.False, "The same one twice.");
                    foreach (string two in goblins.Where(other => other != one)) Assert.That(Ready(form, one, two), Is.True, one + " " + two);
                }
                Assert.That(Ready(form, "goblin_archer", "crossbowman"), Is.False, "No basic class."); Assert.That(Ready(form, "skeleton_warrior", "skeleton_archer"), Is.False);
            }
            foreach (var (form, one, two) in new[] { ("wight", "skeleton_warrior", "skeleton_archer"), ("ghoul", "zombie_ravager", "zombie_bulwark") })
            { Assert.That(Ready(form, one), Is.False); Assert.That(Ready(form, two), Is.False); Assert.That(Ready(form, one, two), Is.True); }
            foreach (var (part, form) in new[] { ("hobgoblin_tactician", "hobgoblin"), ("bugbear_crusher", "bugbear"), ("wight_sentinel", "wight"), ("wight_reaper", "wight") })
            { Assert.That(Ready(part), Is.False); Assert.That(Ready(part, form), Is.True); }
        }
    }
}
#endif
