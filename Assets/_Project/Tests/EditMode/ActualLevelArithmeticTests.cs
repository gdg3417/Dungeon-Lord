#if UNITY_EDITOR
using System;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Expectations independently evaluated from the approved v0.1 workbook.
    public class ActualLevelArithmeticTests
    {
        private const string Warrior = "adventurer.class.warrior";
        private const string Ranger = "adventurer.class.ranger";
        private const string Cleric = "adventurer.class.cleric";
        private const string Mage = "adventurer.class.mage";
        private const string Skeleton = "placement.option.monster.skeleton";
        private ActualLevelCombatRules rules;

        [SetUp]
        public void LoadRules() => rules = ActualLevelCombatRules.Load();

        [Test]
        public void DerivedStatsRoundAtTheirDocumentedPrecision()
        {
            var stats = rules.Resolve(Warrior, 1, requireEnabled: true);
            CollectionAssert.AreEqual(new[] { 140, 100, 140, 60, 90, 100 }, stats.Attributes);
            Assert.That(stats.MaxHealth, Is.EqualTo(10)); // 3 + 14 * 0.5
            Assert.That(stats.Attack, Is.EqualTo(31)); // (1.42 + 14 * 0.12) * 10
            Assert.That(stats.Initiative, Is.EqualTo(300)); // (25 + 10 * 0.5) * 10
            Assert.That(stats.PhysicalDefense, Is.EqualTo(14)); // (.25 + 14*.045 + .5) * 10 = 13.8 => 14
            Assert.That(stats.MagicalDefense, Is.EqualTo(8)); // (.25 + 9*.045 + .1) * 10 = 7.55, rounded away from zero
        }

        [Test]
        public void PhysicalAndMagicalAttacksSelectIndependentTargetDefenses()
        {
            var target = rules.Resolve(Skeleton, 1, requireEnabled: true);
            var physical = rules.ResolveAttack(rules.Resolve(Warrior, 1), Skeleton, target, 10);
            var magical = rules.ResolveAttack(rules.Resolve(Mage, 1), Skeleton, target, 10);

            Assert.That(physical.Defense, Is.EqualTo(target.PhysicalDefense));
            Assert.That(physical.Defense, Is.EqualTo(10)); // (.2 + .54 + .25) * 10 => 9.9 => 10
            Assert.That(physical.Damage, Is.EqualTo(2)); // (31-10)/10 = 2.1, rounded to integer
            Assert.That(magical.Defense, Is.EqualTo(target.MagicalDefense));
            Assert.That(magical.Defense, Is.EqualTo(6)); // (.2 + .315 + .05) * 10 => 5.65 => 6
            Assert.That(magical.Damage, Is.EqualTo(4)); // (41-6)/10 = 3.5, away from zero
        }

        [Test]
        public void PinnedTargetSubtypeResistanceAndVulnerabilityAreAppliedPerSubtype()
        {
            var target = rules.Resolve(Skeleton, 1);
            var resistant = rules.ResolveAttack(rules.Resolve(Ranger, 1), Skeleton, target, 20);
            var vulnerable = rules.ResolveAttack(rules.Resolve(Cleric, 5), Skeleton, target, 10);

            Assert.That(resistant.Subtype, Is.EqualTo("Piercing"));
            Assert.That(resistant.SubtypeReduction, Is.EqualTo(0.2m));
            Assert.That(resistant.Damage, Is.EqualTo(2)); // 2.1 * (1-.2) = 1.68 -> 2
            Assert.That(vulnerable.Subtype, Is.EqualTo("Radiant"));
            Assert.That(vulnerable.SubtypeReduction, Is.EqualTo(-0.25m));
            Assert.That(vulnerable.Damage, Is.EqualTo(4)); // (3.8 - .6) * 1.25 = 4
        }

        [Test]
        public void DamageIsClippedToRemainingHealthAndDefenseCanAbsorbAllDamage()
        {
            var target = rules.Resolve(Skeleton, 1);
            var clipped = rules.ResolveAttack(rules.Resolve(Mage, 1), Skeleton, target, 1);
            var absorber = rules.Resolve(Skeleton, 20);
            var absorbed = rules.ResolveAttack(rules.Resolve(Warrior, 1), Skeleton, absorber, 20);
            Assert.That(clipped.Damage, Is.EqualTo(1));
            Assert.That(absorbed.Defense, Is.EqualTo(32)); // (36.5*.025 + 46.2*.045 + .25) * 10 => 32
            Assert.That(absorbed.Damage, Is.EqualTo(0));
            Assert.That(rules.Spill(absorbed, false), Is.EqualTo(0.31m)); // legal attack power spills even when fully absorbed
        }

        [Test]
        public void SpillAndDeathArithmeticUsesActionActorAndEliteFactors()
        {
            var melee = rules.ResolveAttack(rules.Resolve(Warrior, 1), Skeleton, rules.Resolve(Skeleton, 1), 20);
            var monsterMelee = rules.ResolveAttack(rules.Resolve(Skeleton, 1), Warrior,
                rules.Resolve(Warrior, 1), 20);
            var magic = rules.ResolveAttack(rules.Resolve(Mage, 1), Skeleton, rules.Resolve(Skeleton, 1), 20);

            Assert.That(rules.Spill(melee, false), Is.EqualTo(0.31m)); // 3.1 * melee .10
            Assert.That(rules.Spill(monsterMelee, true), Is.EqualTo(0.1085m)); // 3.1 * .10 * monster .35
            Assert.That(rules.Spill(magic, false), Is.EqualTo(0.82m)); // 4.1 * ordinary magic .20
            Assert.That(rules.Death(3, false), Is.EqualTo(15m)); // level * 5
            Assert.That(rules.Death(3, true), Is.EqualTo(37.5m)); // level * 5 * elite 2.5
        }

        // The eight classes of step 2, read off the workbook's Curves sheet. Attack, initiative and defenses in tenths.
        [TestCase("goblin_archer", 1, 6, 31, 350, 7, 6, "Piercing", 4)] [TestCase("goblin_archer", 5, 9, 46, 412, 12, 10, "Piercing", 4)]
        [TestCase("goblin_spearman", 1, 8, 31, 340, 9, 6, "Piercing", 1)] [TestCase("goblin_spearman", 5, 11, 45, 380, 16, 9, "Piercing", 1)]
        [TestCase("goblin_rogue", 1, 6, 31, 480, 7, 7, "Piercing", 1)] [TestCase("goblin_rogue", 5, 9, 48, 550, 13, 12, "Piercing", 1)]
        [TestCase("goblin_shaman", 1, 6, 21, 320, 6, 11, "Arcane", 3)] [TestCase("goblin_shaman", 5, 9, 36, 350, 10, 17, "Arcane", 3)]
        [TestCase("skeleton_warrior", 1, 14, 21, 230, 18, 7, "Slashing", 1)] [TestCase("skeleton_warrior", 5, 18, 33, 256, 23, 10, "Slashing", 1)]
        [TestCase("skeleton_archer", 1, 8, 31, 300, 9, 7, "Piercing", 4)] [TestCase("skeleton_archer", 5, 11, 46, 362, 14, 11, "Piercing", 4)]
        [TestCase("zombie_ravager", 1, 14, 51, 220, 10, 5, "Slashing", 1)] [TestCase("zombie_ravager", 5, 18, 71, 252, 16, 8, "Slashing", 1)]
        [TestCase("zombie_bulwark", 1, 22, 21, 120, 22, 6, "Bludgeoning", 1)] [TestCase("zombie_bulwark", 5, 28, 33, 134, 28, 9, "Bludgeoning", 1)]
        public void EveryClassHasTheValuesOfTheWorkbook(string name, int level, int health, int attack, int initiative,
            int physical, int magical, string subtype, int range)
        {
            var stats = rules.Resolve("combat.profile.monster." + name, level, requireEnabled: true);
            Assert.That((stats.MaxHealth, stats.Attack, stats.Initiative, stats.PhysicalDefense, stats.MagicalDefense, stats.Subtype, stats.Range),
                Is.EqualTo((health, attack, initiative, physical, magical, subtype, range)));
        }

        // Badly hurt, both Zombie classes take less damage. 35 percent of 22 is 7.7, and 30 percent of 14 is 4.2.
        [TestCase("zombie_bulwark", 7, .15)]
        [TestCase("zombie_ravager", 4, .1)]
        public void ResilienceOfTheZombieClassesStartsExactlyAtItsThreshold(string name, int wounded, double less)
        {
            string id = "combat.profile.monster." + name;
            var stats = rules.Resolve(id, 1);
            var mage = rules.Resolve(Mage, 1);
            Assert.That(rules.ResolveAttack(mage, id, stats, wounded).AppliedReduction -
                rules.ResolveAttack(mage, id, stats, wounded + 1).AppliedReduction, Is.EqualTo((decimal)less));
        }

        [Test]
        public void InvalidAndDisabledSourcesAreRejectedByPinnedRules()
        {
            Assert.Throws<ArgumentException>(() => rules.Resolve("not.a.pinned.profile", 1));
            Assert.Throws<ArgumentException>(() => rules.Resolve("combat.profile.monster.wight_lord", 1, true));
            Assert.Throws<ArgumentException>(() => rules.Resolve(Warrior, 0));
            byte[] altered = rules.Source;
            altered[0] ^= 1;
            Assert.Throws<ArgumentException>(() => new ActualLevelCombatRules(altered));
        }
    }
}
#endif
