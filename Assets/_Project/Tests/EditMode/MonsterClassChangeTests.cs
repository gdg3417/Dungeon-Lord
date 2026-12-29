#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Buying a class, taking it up again and what every class needs to be offered (step 2 design, sections 1 and 2).
    public class MonsterClassChangeTests
    {
        const string Goblin = MvpDungeonPlacementIds.GoblinOptionId, Archer = "combat.profile.monster.goblin_archer",
            Rogue = "combat.profile.monster.goblin_rogue", Shaman = "combat.profile.monster.goblin_shaman";
        static readonly MonsterProgressionRules Rules = MonsterProgressionRules.Load();
        static readonly MonsterRecoveryRules Recovery = MonsterRecoveryRules.EditorFallback();
        static string[] Kinds => Rules.Combat.EnabledMonsterIds.Where(Rules.IsKind).ToArray();

        static MonsterContinuityRecord Take(MonsterContinuityRecord monster, string kind, string profile, out double charge)
        {
            Assert.That(Rules.TryChangeClass(monster, kind, profile, Recovery, out var changed, out charge), Is.Null, profile);
            Assert.That(changed.Investment.Valid(changed.Level), Is.True);
            return changed;
        }
        static int Maximum(string profile, int level) { Assert.That(Rules.TryGetStats(profile, level, out var stats), Is.True); return stats.MaxHealth; }

        [TestCase("goblin_archer", 12, 3)] [TestCase("goblin_spearman", 12, 3)] [TestCase("goblin_rogue", 12, 3)] [TestCase("goblin_shaman", 18, 5)]
        [TestCase("skeleton_warrior", 15, 4)] [TestCase("skeleton_archer", 12, 3)] [TestCase("zombie_ravager", 18, 5)] [TestCase("zombie_bulwark", 20, 5)]
        [TestCase("crossbowman", 24, 6)] [TestCase("boneguard", 25, 7)]
        public void EveryClassHasItsApprovedPriceAndReturnFee(string name, int price, int fee)
        {
            string profile = "combat.profile.monster." + name;
            Assert.That((Rules.ClassMana(profile), Rules.ReturnMana(profile)), Is.EqualTo(((double)price, (double)fee)));
        }

        [Test]
        public void AClassIsPaidOnceAndTakenUpAgainForAPart()
        {
            var plain = Rules.Recruit("m.0", Goblin, 3, 10);
            var archer = Take(plain, Goblin, Archer, out double charge);
            Assert.That((charge, archer.ActiveProfile, archer.Level, archer.AssignmentId), Is.EqualTo((12d, Archer, 3, "m.0")));
            Assert.That(archer.Health, Is.EqualTo(Maximum(Archer, 3)), "A healthy monster stays healthy.");
            var shaman = Take(archer, Goblin, Shaman, out charge);
            Assert.That(charge, Is.EqualTo(18));
            double refund = Rules.RetirementRefund(shaman.Investment);
            Assert.That(refund, Is.EqualTo(Rules.RetirementRefund(plain.Investment) + (double)(.8m * 30)), "80 percent of both classes.");
            var again = Take(shaman, Goblin, Archer, out charge);
            Assert.That((charge, again.ActiveProfile), Is.EqualTo((3d, Archer)));
            Assert.That(again.Investment.Profiles.Select(paid => paid.Id), Is.EqualTo(new[] { Archer, Shaman }));
            Assert.That(Rules.RetirementRefund(again.Investment), Is.EqualTo(refund), "The fee is never given back.");
        }

        // An advanced class follows its first class. Whoever takes it at once pays for both, and each part stays its own payment.
        [TestCase("goblin_archer", "crossbowman", 12, 24, 3, 6)]
        [TestCase("skeleton_warrior", "boneguard", 15, 25, 4, 7)]
        public void AnAdvancedClassCostsBothPartsWhateverTheWay(string lower, string upper, int first, int second, int lowerFee, int upperFee)
        {
            lower = "combat.profile.monster." + lower; upper = "combat.profile.monster." + upper;
            Assert.That(Rules.Through(upper), Is.EqualTo(lower)); Assert.That(Rules.Through(lower), Is.Null);
            string kind = Kinds.Single(item => Rules.ClassesOf(item).Contains(upper));
            var plain = Rules.Recruit("m.0", kind, 6, 10);
            var direct = Take(plain, kind, upper, out double both);
            var steps = Take(Take(plain, kind, lower, out double one), kind, upper, out double two);
            Assert.That((one, two, both), Is.EqualTo(((double)first, (double)second, (double)(first + second))));
            foreach (var monster in new[] { direct, steps })
            {
                Assert.That(monster.ActiveProfile, Is.EqualTo(upper));
                Assert.That(monster.Investment.Profiles.Select(paid => (paid.Id, paid.Mana)), Is.EquivalentTo(new[] { (lower, (double)first), (upper, (double)second) }));
                Assert.That(Rules.RetirementRefund(monster.Investment), Is.EqualTo(Rules.RetirementRefund(plain.Investment) + (double)(.8m * (first + second))).Within(1e-9));
            }
            // Each class can be taken up again for a part of its own price, also the lower one of a monster that never had it.
            var back = Take(direct, kind, lower, out double fee);
            Assert.That(fee, Is.EqualTo(lowerFee));
            Take(back, kind, upper, out fee);
            Assert.That(fee, Is.EqualTo(upperFee));
            // An advanced class without its first one was never paid properly.
            Assert.That(Rules.ValidPayments(kind, direct.Investment.Profiles), Is.True);
            Assert.That(Rules.ValidPayments(kind, new[] { new ProfilePayment(upper, second) }), Is.False);
        }

        // With one health left a class with less health would round to nothing. Who lives stays alive.
        [Test]
        public void ALivingMonsterKeepsAtLeastOneHealth()
        {
            Assert.That(MonsterProgressionRules.ScaleHealth(1, 30, 100), Is.EqualTo(1));
            Assert.That(MonsterProgressionRules.ScaleHealth(0, 30, 100), Is.Zero);
            Assert.That(MonsterProgressionRules.ScaleHealth(50, 30, 100), Is.EqualTo(15));
        }

        [Test]
        public void WhatIsNotAClassOfThisMonsterIsRefused()
        {
            var plain = Rules.Recruit("m.0", Goblin, 1, 10);
            void Refused(MonsterContinuityRecord monster, string kind, string profile)
            {
                Assert.That(Rules.TryChangeClass(monster, kind, profile, Recovery, out var changed, out double charge), Is.Not.Null, profile);
                Assert.That(changed, Is.Null); Assert.That(charge, Is.Zero);
            }
            // Of another kind, back to the plain form, nothing, one that comes later, and the one it has.
            foreach (string profile in new[] { "combat.profile.monster.skeleton_archer", Goblin, null, "", "combat.profile.monster.bugbear" }) Refused(plain, Goblin, profile);
            Refused(Take(plain, Goblin, Archer, out _), Goblin, Archer);
            Refused(null, Goblin, Archer);
        }

        // Changing to and fro is no way to heal: it moves the health by 1 at most, and it always costs more than healing that much.
        [Test]
        public void SwitchingToAndFroNeverHealsForLess()
        {
            int largest = 0, checkedMonsters = 0;
            foreach (string kind in Kinds)
            foreach (string first in Rules.ClassesOf(kind))
            foreach (string second in Rules.ClassesOf(kind).Where(other => other != first))
            for (int level = 1; level <= Rules.MaximumLevel; level++)
            for (int health = 1; health <= Maximum(first, level); health++)
            {
                var both = Take(Take(Rules.Recruit("m.0", kind, level, 10), kind, second, out _), kind, first, out _);
                both.Health = health;
                var now = both; double paid = 0;
                for (int turn = 0; turn < 3; turn++)
                {
                    now = Take(now, kind, second, out double there);
                    Assert.That(now.Health, Is.GreaterThan(0).And.LessThanOrEqualTo(Maximum(second, level)), "It stays alive.");
                    now = Take(now, kind, first, out double back);
                    paid += there + back;
                    largest = Math.Max(largest, Math.Abs(now.Health - health));
                    Assert.That(Math.Abs(now.Health - health), Is.LessThanOrEqualTo(1), $"{first} {second} level {level} health {health} turn {turn}");
                    Assert.That((now.Health - health) * Recovery.ManaPerHealth, Is.LessThan(paid));
                }
                checkedMonsters++;
            }
            TestContext.WriteLine($"{checkedMonsters} monsters, largest difference {largest}");
        }

        // A defeated monster stays defeated, with its share of the way back.
        [Test]
        public void ADefeatedMonsterChangesItsClassAndStaysDefeated()
        {
            foreach (string kind in Kinds)
            foreach (string profile in Rules.ClassesOf(kind))
            for (int level = 1; level <= Rules.MaximumLevel; level++)
            {
                var monster = Rules.Recruit("m.0", kind, level, 10);
                int ready = Recovery.ReadinessForMaximum(monster.Health);
                monster.RevivalRequired = true;
                for (int health = 0; health < ready; health++)
                {
                    monster.Health = health;
                    string reason = Rules.TryChangeClass(monster, kind, profile, Recovery, out var changed, out _);
                    if (reason != null) { Assert.That(reason, Is.EqualTo(MonsterProgressionRules.RevivalRounding)); continue; }
                    Assert.That(changed.RevivalRequired, Is.True);
                    Assert.That(changed.Health, Is.LessThan(Recovery.ReadinessForMaximum(Maximum(profile, level))));
                }
            }
        }

        // Nobody can be offered a class without research, texts and a picture.
        [Test]
        public void EveryClassHasResearchTextsAndAPicture()
        {
            var texts = UnityEngine.JsonUtility.FromJson<Texts>(File.ReadAllText("Assets/_Project/Data/Bootstrap/string_table_en.json"))
                .entries.ToDictionary(entry => entry.key, entry => entry.text, StringComparer.Ordinal);
            var research = UnityEngine.JsonUtility.FromJson<Catalog>(File.ReadAllText("Assets/_Project/Resources/research_projects.json"));
            var pictures = UnityEngine.JsonUtility.FromJson<PictureList>(File.ReadAllText("Assets/_Project/UI/ProductionDungeon/pictures.json"));
            foreach (string profile in Kinds.SelectMany(Rules.ClassesOf))
            {
                var project = research.projects.Single(item => item.unlocksOptionId == profile);
                foreach (string key in new[] { profile + ".display_name", profile + ".role", project.nameKey, project.descriptionKey })
                { Assert.That(texts.TryGetValue(key, out string text), Is.True, key); Assert.That(text, Is.Not.Empty.And.Not.Contain("\u2013").And.Not.Contain("\u2014")); }
                var picture = pictures.Pictures.Single(item => item.OptionId == profile);
                Assert.That(picture.Size, Is.InRange(.1f, 1f));
                Assert.That(File.Exists("Assets/_Project/UI/ProductionDungeon/Art/" + picture.Picture + ".png"), Is.True, picture.Picture);
            }
        }
        [Serializable] private sealed class Texts { public Entry[] entries; }
        [Serializable] private sealed class Entry { public string key, text; }
        [Serializable] private sealed class Catalog { public Project[] projects; }
        [Serializable] private sealed class Project { public string nameKey, descriptionKey, unlocksOptionId; }
        [Serializable] private sealed class PictureList { public Row[] Pictures; }
        [Serializable] private sealed class Row { public string OptionId, Picture; public float Size; }
    }
}
#endif
