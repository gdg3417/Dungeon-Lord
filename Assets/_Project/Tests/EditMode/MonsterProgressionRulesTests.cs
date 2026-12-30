#if UNITY_EDITOR
using System;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public class MonsterProgressionRulesTests
    {
        [Test]
        public void AuthoredPolicyUsesStarterCapPricesAndRefund()
        {
            var rules = MonsterProgressionRules.Load();
            Assert.That(rules.MaximumLevel, Is.EqualTo(20));
            Assert.That((rules.ProgressionMana(1, 5), rules.ProgressionMana(1, 20)), Is.EqualTo((14d, 209d)));
            Assert.That(rules.TryGetStats(MvpDungeonPlacementIds.GoblinOptionId, 5, out var stats), Is.True);
            Assert.That(stats.MaxHealth, Is.EqualTo(11));
            Assert.That(rules.TryGetStats("combat.profile.monster.nobody", 1, out _), Is.False);
            Assert.That(rules.TryGetStats(MvpDungeonPlacementIds.GoblinOptionId, 21, out _), Is.False);
            var recruited = rules.Recruit("monster-1", MvpDungeonPlacementIds.GoblinOptionId, 1, 10d);
            Assert.That(recruited.Investment.Valid(recruited.Level), Is.True);
            Assert.That(rules.RetirementRefund(recruited.Investment), Is.EqualTo(10d));
            var fullyInvested = new MonsterInvestment(10d, 1, new[] { 2d, 3d, 4d, 5d });
            Assert.That(rules.RetirementRefund(fullyInvested), Is.EqualTo(21.2d)); // base at 100%; upgrades at 80%
            var historicalUpgrade = new MonsterInvestment(null, 1, new[] { 2d });
            Assert.That(rules.RetirementRefund(historicalUpgrade), Is.EqualTo(1.6d));
        }

        [TestCase("\"FormatVersion\":8", "\"FormatVersion\":7")]
        // Visitors: beyond the levels of the game, chances that are not a whole, a certainty that falls, and spans that do not reach every level.
        [TestCase("\"MaximumLevel\":20,\"RarityPercent\"", "\"MaximumLevel\":21,\"RarityPercent\"")]
        [TestCase("\"DeepestWeight\":30", "\"DeepestWeight\":31")]
        [TestCase("\"RewardWeight\":40", "\"RewardWeight\":39")]
        [TestCase("[750,875,1000]", "[750,700,1000]")]
        [TestCase("\"SpreadPerBand\":[2,3,4,4]", "\"SpreadPerBand\":[2,3,4]")]
        [TestCase("\"EliteFamousPerMille\":100", "\"EliteFamousPerMille\":9")]
        [TestCase("\"ReachReports\":10", "\"ReachReports\":0")]
        [TestCase("\"ExpectedPercent\":60", "\"ExpectedPercent\":\"60\"")]
        // A class for nothing, and a return fee of nothing or more than the class.
        [TestCase("\"Mana\":12", "\"Mana\":0")]
        [TestCase("\"ReturnFeeNumerator\":1", "\"ReturnFeeNumerator\":0")]
        [TestCase("\"ReturnFeeNumerator\":1", "\"ReturnFeeNumerator\":5")]
        [TestCase("\"MaximumLevel\":20", "\"MaximumLevel\":21")]
        [TestCase("[2,3,4,5,", "[2,3,4,-5,")]
        [TestCase("\"RetirementRefundNumerator\":4,\"RetirementRefundDenominator\":5", "\"RetirementRefundNumerator\":2,\"RetirementRefundDenominator\":1")]
        // A class twice, one that nobody knows, a kind that cannot be bought, and a kind listed as its own class.
        [TestCase("\"Id\":\"combat.profile.monster.goblin_archer\"", "\"Id\":\"combat.profile.monster.goblin_rogue\"")]
        [TestCase("\"Id\":\"combat.profile.monster.goblin_archer\"", "\"Id\":\"combat.profile.monster.nobody\"")]
        [TestCase("\"Kind\":\"combat.profile.monster.zombie\"", "\"Kind\":\"combat.profile.monster.goblin_rogue\"")]
        [TestCase("\"Id\":\"combat.profile.monster.goblin_archer\"", "\"Id\":\"placement.option.monster.goblin\"")]
        // Somebody twice in the order, nobody at all, and a wrong or double kind that shares its targets.
        [TestCase("[\"adventurer.class.mage\",\"adventurer.class.ranger\"", "[\"adventurer.class.mage\",\"adventurer.class.mage\"")]
        [TestCase("[\"adventurer.class.mage\",\"adventurer.class.ranger\",\"adventurer.class.cleric\",\"adventurer.class.rogue\",\"adventurer.class.warrior\"]", "[]")]
        [TestCase("\"SharedFocusKinds\":[\"placement.option.monster.goblin\"]", "\"SharedFocusKinds\":[\"combat.profile.monster.goblin_rogue\"]")]
        [TestCase("\"SharedFocusKinds\":[", "\"SharedFocusKinds\":[\"placement.option.monster.goblin\",")]
        // An achievement or an ability twice, one that needs nothing, one of nobody, and one that never works.
        [TestCase("achievement.skeleton_warrior.damage_survived", "achievement.goblin_archer.damaging_hits")]
        [TestCase("\"Needed\":30", "\"Needed\":0")]
        [TestCase("\"Profile\":\"combat.profile.monster.goblin_shaman\"", "\"Profile\":\"combat.profile.monster.nobody\"")]
        [TestCase("\"LastingRounds\":3", "\"LastingRounds\":0")]
        [TestCase("\"WaitingRounds\":0", "\"WaitingRounds\":-2")]
        // Numbers that an ability of this kind does not have, or lacks.
        [TestCase("\"Use\":\"friend\"", "\"Use\":\"attack\"")]
        [TestCase("\"Use\":\"friend\"", "\"Use\":\"shield\"")]
        [TestCase("\"Use\":\"attack\"", "\"Use\":\"wish\"")]
        [TestCase("\"ProtectionPercent\":40", "\"ProtectionPercent\":0")]
        [TestCase("\"HealthPercent\":50", "\"HealthPercent\":101")]
        // An advanced class behind nothing known, behind itself, and behind one of another monster.
        [TestCase("\"Through\":\"combat.profile.monster.goblin_archer\"", "\"Through\":\"combat.profile.monster.nobody\"")]
        [TestCase("\"Through\":\"combat.profile.monster.goblin_archer\"", "\"Through\":\"combat.profile.monster.crossbowman\"")]
        [TestCase("\"Through\":\"combat.profile.monster.goblin_archer\"", "\"Through\":\"combat.profile.monster.skeleton_archer\"")]
        // A form behind an ordinary class, one that is neither true nor false, and a class whose form became a class behind another one.
        [TestCase("\"Id\":\"combat.profile.monster.hobgoblin\",\"Kind\":\"placement.option.monster.goblin\",\"Through\":\"\"", "\"Id\":\"combat.profile.monster.hobgoblin\",\"Kind\":\"placement.option.monster.goblin\",\"Through\":\"combat.profile.monster.goblin_archer\"")]
        [TestCase("\"Form\":true", "\"Form\":1")] [TestCase("\"Form\":false,", "")]
        [TestCase("\"Through\":\"combat.profile.monster.hobgoblin\"", "\"Through\":\"combat.profile.monster.crossbowman\"")]
        [TestCase("\"Through\":\"combat.profile.monster.hobgoblin\"", "\"Through\":\"combat.profile.monster.wight\"")]
        [TestCase("\"PowerPercent\":25", "\"PowerPercent\":0")]
        [TestCase("\"ManaPercent\":25", "\"ManaPercent\":-1")]
        [TestCase("\"Counts\":\"damaging_hits\"", "\"Counts\":\"wishes\"")]
        // A class that needs a room of its own, no number where a room stands, and a boss that looks more dangerous than there are levels.
        [TestCase("\"OnlyRoom\":\"\"", "\"OnlyRoom\":\"spatial.room.large_chamber\"")]
        [TestCase("\"OnlyRoom\":\"\"", "\"OnlyRoom\":1")]
        [TestCase("\"BossLevels\":4", "\"BossLevels\":21")]
        // An order that needs nobody, one of a monster without a group, one that makes weaker, fear that makes stronger, and fear of everything.
        [TestCase("\"LeastTargets\":1", "\"LeastTargets\":0")]
        [TestCase("\"LeastTargets\":0", "\"LeastTargets\":1")]
        [TestCase("\"Use\":\"visitors\"", "\"Use\":\"group\"")]
        [TestCase("\"Use\":\"group\"", "\"Use\":\"visitors\"")]
        [TestCase("\"PowerPercent\":-25", "\"PowerPercent\":25")]
        [TestCase("\"PowerPercent\":-25", "\"PowerPercent\":-100")]
        // Deeds of nobody, of somebody without a group, and of the same one twice.
        [TestCase("\"Profiles\":[\"combat.profile.monster.goblin_archer\"]", "\"Profiles\":[]")]
        [TestCase("\"Profiles\":[\"combat.profile.monster.hobgoblin\",", "\"Profiles\":[\"combat.profile.monster.wight\",")]
        [TestCase("\"Profiles\":[\"combat.profile.monster.hobgoblin\",", "\"Profiles\":[\"combat.profile.monster.hobgoblin_tactician\",")]
        [TestCase("\"Counts\":\"damaging_hits\",\"Opens\":\"combat.profile.monster.crossbowman\"", "\"Counts\":\"damaging_hits\",\"Opens\":\"\"")]
        public void RejectsMalformedPolicyValues(string from, string to)
        {
            string authored = UnityEngine.Resources.Load<UnityEngine.TextAsset>("monster_progression").text;
            int at = authored.IndexOf(from, StringComparison.Ordinal);
            Assert.That(at, Is.GreaterThanOrEqualTo(0), from);
            string changed = authored.Substring(0, at) + to + authored.Substring(at + from.Length);
            var combat = ActualLevelCombatRules.Load();
            Assert.DoesNotThrow(() => new MonsterProgressionRules(Encoding.UTF8.GetBytes(authored), combat));
            Assert.Throws<ArgumentException>(() => new MonsterProgressionRules(Encoding.UTF8.GetBytes(changed), combat));
        }

        // Its own deeds count for a class, up to what is needed, and nothing else changes.
        [Test]
        public void AchievementsCountOnlyTheirOwnDeedsAndStopWhenTheyAreFull()
        {
            var rules = MonsterProgressionRules.Load();
            const string archer = "combat.profile.monster.goblin_archer", warrior = "combat.profile.monster.skeleton_warrior";
            var dungeon = MonsterContinuityState.Empty(true, true, true);
            Assert.That(rules.Count(dungeon, archer, MonsterProgressionRules.DamageSurvived, 5), Is.SameAs(dungeon));
            Assert.That(rules.Count(dungeon, MvpDungeonPlacementIds.GoblinOptionId, MonsterProgressionRules.DamagingHits, 1), Is.SameAs(dungeon));
            Assert.That(rules.Count(dungeon, archer, MonsterProgressionRules.DamagingHits, 0), Is.SameAs(dungeon));
            dungeon = rules.Count(dungeon, warrior, MonsterProgressionRules.DamageSurvived, 79);
            for (int hit = 0; hit < 31; hit++) dungeon = rules.Count(dungeon, archer, MonsterProgressionRules.DamagingHits, 1);
            dungeon = rules.Count(dungeon, warrior, MonsterProgressionRules.DamageSurvived, 6);
            Assert.That(dungeon.Achievements.Select(item => (item.Id, item.Count)), Is.EqualTo(new[] {
                ("achievement.goblin_archer.damaging_hits", 30), ("achievement.skeleton_warrior.damage_survived", 80) }));
            Assert.That(rules.ValidAchievements(dungeon.Achievements), Is.True);
            // The deeds for a boss are added up over all who can do them (D184, D185), and nobody else adds to them.
            const string monster = "combat.profile.monster.";
            foreach (string other in new[] { "goblin_archer", "bugbear", "wight" }) Assert.That(rules.Count(rules.Count(dungeon, monster + other, MonsterProgressionRules.SharedFights, 1),
                monster + other, MonsterProgressionRules.DamagePrevented, 1), Is.SameAs(dungeon), other);
            foreach (string one in new[] { "hobgoblin", "hobgoblin_tactician", "hobgoblin_warlord", "hobgoblin" }) dungeon = rules.Count(dungeon, monster + one, MonsterProgressionRules.SharedFights, 1);
            foreach (string one in new[] { "wight_sentinel", "wight_reaper", "wight_lord" }) dungeon = rules.Count(dungeon, monster + one, MonsterProgressionRules.DamagePrevented, 30);
            Assert.That(dungeon.Achievements.Where(item => !item.Id.Contains("damaging") && !item.Id.Contains("survived")).Select(item => (item.Id, item.Count)), Is.EqualTo(new[] {
                ("achievement.hobgoblin.shared_fights", 4), ("achievement.wight.damage_prevented", 50) }));
            for (int fight = 0; fight < 20; fight++) dungeon = rules.Count(dungeon, monster + "hobgoblin", MonsterProgressionRules.SharedFights, 1);
            Assert.That(dungeon.Achievements.Single(item => item.Id == "achievement.hobgoblin.shared_fights").Count, Is.EqualTo(15));
            Assert.That(rules.ValidAchievements(dungeon.Achievements), Is.True);
        }

        [Test]
        public void TheLatestVisitAddsUpAndANewOneReplacesIt()
        {
            string Numbers(MonsterVisit visit) => string.Join(",", visit.Numbers);
            var visit = MonsterVisit.Add(null, 4, false, 0, 0, 0, 0, 0, 0);
            Assert.That(visit.NoAttack, Is.EqualTo(NoAttackReason.NobodyInReach));
            visit = MonsterVisit.Add(visit, 4, false, 0, 0, 3, 1, 0, 0);
            Assert.That(Numbers(MonsterVisit.Add(visit, 4, true, 0, 0, 5, 0, 0, 0)), Is.EqualTo("4,0,0,8,1,0,0," + (int)NoAttackReason.DefeatedFirst));
            visit = MonsterVisit.Add(MonsterVisit.Add(visit, 4, false, 1, 2, 0, 0, 0, 0), 4, false, 0, 0, 0, 0, 1, 0);
            Assert.That(Numbers(MonsterVisit.Add(visit, 4, true, 0, 0, 0, 0, 0, 2)), Is.EqualTo("4,1,2,3,1,1,2,0"));
            Assert.That(Numbers(MonsterVisit.Add(visit, 5, false, 1, 0, 0, 0, 0, 0)), Is.EqualTo("5,1,0,0,0,0,0,0"));
        }

        // Help is counted in the attack before any defense. Prevented is only what the resilience of a hurt Zombie saves.
        [Test]
        public void HelpAndResilienceChangeADamageAsWritten()
        {
            var combat = MonsterProgressionRules.Load().Combat;
            const string warrior = "adventurer.class.warrior";
            foreach (string id in combat.EnabledMonsterIds)
                for (int level = 1; level <= 5; level++)
                {
                    var stats = combat.Resolve(id, level);
                    var plain = combat.ResolveSpatialAttack(stats, warrior, combat.Resolve(warrior, 1), 1000, 100);
                    var helped = combat.ResolveSpatialAttack(stats, warrior, combat.Resolve(warrior, 1), 1000, 100, 25);
                    Assert.That((plain.Power, plain.Prevented), Is.EqualTo((stats.Attack, 0)));
                    Assert.That(helped.Power, Is.EqualTo((int)Math.Round(stats.Attack * 1.25m, MidpointRounding.AwayFromZero)));
                    Assert.That(helped.Damage, Is.InRange(plain.Damage, plain.Damage + 3), id);
                }
            Assert.That(combat.AbilitySpill(2, 25), Is.EqualTo(2 * .25m * .35m));

            const string zombie = "combat.profile.monster.zombie";
            var hurt = combat.Resolve(zombie, 5);
            int prevented = 0;
            foreach (string id in combat.AdventurerIds)
            {
                var whole = combat.ResolveSpatialAttack(combat.Resolve(id, 5), zombie, hurt, hurt.MaxHealth, 100);
                int left = whole.Damage + 1;
                Assert.That(whole.Prevented, Is.Zero, "Not hurt yet.");
                var wounded = combat.ResolveSpatialAttack(combat.Resolve(id, 5), zombie, hurt, left, 100);
                Assert.That(wounded.Damage + wounded.Prevented, Is.EqualTo(whole.Damage), id);
                Assert.That(combat.ResolveSpatialAttack(combat.Resolve(id, 5), zombie, hurt, 1, 100).Prevented, Is.Zero, "It had only one health left.");
                prevented += wounded.Prevented;
            }
            Assert.That(prevented, Is.Positive);
        }

        // A shield protects together with everything else, and never from more than 80 percent. All increases are added up.
        [Test]
        public void AShieldAndAStrongShotChangeADamageAsWritten()
        {
            var combat = MonsterProgressionRules.Load().Combat;
            const string guard = "combat.profile.monster.boneguard", warrior = "adventurer.class.warrior", crossbow = "combat.profile.monster.crossbowman";
            var target = combat.Resolve(guard, 5);
            int prevented = 0;
            foreach (string id in combat.AdventurerIds)
            for (int level = 1; level <= 20; level++)
            {
                TypedAttack At(int protection) => combat.ResolveSpatialAttack(combat.Resolve(id, level), guard, target, 1000, 100, 0, protection);
                var plain = At(0); var shielded = At(40); var most = At(100);
                Assert.That(plain.Prevented, Is.Zero);
                Assert.That(shielded.Damage + shielded.Prevented, Is.EqualTo(plain.Damage), id + level);
                Assert.That(shielded.AppliedReduction, Is.EqualTo(Math.Min(.8m, plain.AppliedReduction + .4m)), id + level);
                Assert.That(most.AppliedReduction, Is.EqualTo(Math.Min(.8m, plain.AppliedReduction + 1m)), id + level);
                prevented += shielded.Prevented;
            }
            Assert.That(prevented, Is.Positive);
            var shooter = combat.Resolve(crossbow, 10);
            Assert.That(combat.ResolveSpatialAttack(shooter, warrior, combat.Resolve(warrior, 1), 1000, 100, 25 + 75).Power, Is.EqualTo(2 * shooter.Attack));
            var shot = combat.ResolveSpatialAttack(shooter, warrior, combat.Resolve(warrior, 1), 1000, 100, 75);
            Assert.That(combat.Spill(shot, true, skill: true), Is.EqualTo(shot.Power / 10m * .18m * .35m));
        }

        // A class fights, but it is never bought or recruited on its own. Only a form can be hired, as its kind.
        [Test]
        public void ClassesBelongToAKindAndOnlyFormsCanBeHired()
        {
            var rules = MonsterProgressionRules.Load();
            var kinds = new[] { MvpDungeonPlacementIds.GoblinOptionId, MvpDungeonPlacementIds.SkeletonOptionId, MvpDungeonPlacementIds.ZombieOptionId };
            CollectionAssert.AreEquivalent(kinds, rules.Combat.EnabledMonsterIds.Where(rules.IsKind));
            CollectionAssert.AreEqual(new[] { 10, 7, 3 }, kinds.Select(kind => rules.ClassesOf(kind).Count()));
            foreach (string profile in kinds.SelectMany(rules.ClassesOf))
            {
                Assert.That(rules.IsKind(profile), Is.False, profile);
                Assert.That(rules.TryGetStats(profile, 1, out _), Is.True, profile);
                Assert.Throws<ArgumentException>(() => rules.Recruit("monster-1", profile, 1, 10d), profile);
            }
            CollectionAssert.AreEquivalent(new[] { "hobgoblin", "bugbear", "hobgoblin_warlord", "wight", "wight_lord", "ghoul" }.Select(name => "combat.profile.monster." + name), kinds.SelectMany(rules.ClassesOf).Where(rules.IsForm));
            foreach (string wrong in new[] { "combat.profile.monster.goblin_archer", "combat.profile.monster.hobgoblin_tactician", "combat.profile.monster.wight", kinds[0], "" })
                Assert.Throws<ArgumentException>(() => rules.Recruit("monster-1", kinds[0], 1, 10d, wrong), wrong);
            Assert.That(rules.Tactics("combat.profile.monster.hobgoblin").FocusGroup, Is.EqualTo(MvpDungeonPlacementIds.GoblinOptionId));
            Assert.That(rules.Tactics("adventurer.class.mage"), Is.Null);
            Assert.That(rules.Tactics(MvpDungeonPlacementIds.SkeletonOptionId).FocusGroup, Is.Null);
            Assert.That(rules.Tactics("combat.profile.monster.goblin_shaman").FocusGroup, Is.EqualTo(MvpDungeonPlacementIds.GoblinOptionId));
        }

        // Only the two bosses need a Large Chamber. They look 4 levels more dangerous, every other stronger form and class 2 (X6).
        [Test]
        public void OnlyTheTwoBossesNeedALargeChamber()
        {
            var rules = MonsterProgressionRules.Load();
            const string monster = "combat.profile.monster.", chamber = "spatial.room.large_chamber";
            CollectionAssert.AreEquivalent(new[] { monster + "hobgoblin_warlord", monster + "wight_lord" }, rules.Combat.EnabledMonsterIds.Where(id => rules.OnlyRoom(id) != null));
            foreach (string id in rules.Combat.EnabledMonsterIds)
            {
                bool boss = rules.OnlyRoom(id) != null;
                if (boss) Assert.That(rules.OnlyRoom(id), Is.EqualTo(chamber));
                Assert.That(rules.DangerLevels(id), Is.EqualTo(boss ? 4 : rules.IsClass(id) && rules.IsAdvanced(id) ? 2 : 0), id);
                Assert.That(rules.Tactics(id).SharesFights, Is.EqualTo(id.Contains("hobgoblin")), id);
            }
            Assert.That(rules.OnlyRoom(null), Is.Null);
            var order = rules.Tactics(monster + "hobgoblin_warlord").Ability; var dread = rules.Tactics(monster + "wight_lord").Ability;
            Assert.That((order.Id, order.Use, order.PowerPercent, order.LastingRounds, order.WaitingRounds, order.LeastTargets, order.ManaPercent),
                Is.EqualTo(("ability.rallying_order", AbilityUse.HelpGroup, 25, 2, 3, 1, 25)));
            Assert.That((dread.Id, dread.Use, dread.PowerPercent, dread.LastingRounds, dread.WaitingRounds, dread.LeastTargets, dread.ManaPercent),
                Is.EqualTo(("ability.dread_presence", AbilityUse.WeakenVisitors, -25, 2, 3, 2, 35)));
        }

        [Test]
        public void InvestmentRequiresContiguousBoundedProvenanceAndKeepsHistoricalUnknown()
        {
            var verified = new MonsterInvestment(8d, 1, new[] { 2d, 3d });
            Assert.That(verified.Valid(3), Is.True);
            Assert.That(verified.Valid(4), Is.False);
            Assert.That(new MonsterInvestment(8d, 1, new[] { 2d, double.NaN }).Valid(3), Is.False);
            Assert.That(new MonsterInvestment(8d, 1, new[] { 2d, -1d }).Valid(3), Is.False);
            Assert.That(new MonsterInvestment(8d, 2, new[] { 3d, 4d }).Valid(4), Is.False);
            Assert.That(MonsterInvestment.Historical().BaseMana, Is.Null);
            Assert.That(MonsterInvestment.Historical().Valid(1), Is.True);
            Assert.That(MonsterInvestment.Historical().Valid(3), Is.False);
            Assert.That(new MonsterInvestment(null, 3, Array.Empty<double>()).Valid(3), Is.False);
            Assert.That(new MonsterInvestment(0d, 1, Array.Empty<double>()).Valid(1), Is.True);
        }

        [Test]
        public void DirectAndSequentialProgressionHaveTheSameStatsAndActualPayments()
        {
            var rules = MonsterProgressionRules.Load();
            var recovery = MonsterRecoveryRules.EditorFallback();
            const string option = MvpDungeonPlacementIds.GoblinOptionId;
            var direct = rules.Recruit("direct", option, 5, 20);
            var sequential = rules.Recruit("sequential", option, 1, 20);
            double total = 20;
            for (int level = 2; level <= 5; level++)
            {
                Assert.That(rules.TryAdvance(sequential, option, level, recovery, out sequential, out double charge), Is.Null);
                total += charge;
            }
            Assert.That(sequential.AssignmentId, Is.EqualTo("sequential"));
            Assert.That(direct.AssignmentId, Is.Not.EqualTo(sequential.AssignmentId));
            Assert.That(sequential.Health, Is.EqualTo(direct.Health));
            Assert.That(sequential.Investment.BaseMana, Is.EqualTo(direct.Investment.BaseMana));
            CollectionAssert.AreEqual(direct.Investment.MarginalMana, sequential.Investment.MarginalMana);
            Assert.That(total, Is.EqualTo(34));
            Assert.That(rules.RetirementRefund(direct.Investment), Is.EqualTo(31.2));
        }

        [TestCase(MvpDungeonPlacementIds.GoblinOptionId, 1, 5, 2)]
        [TestCase(MvpDungeonPlacementIds.SkeletonOptionId, 2, 7, 3)]
        public void RejectsOnlyAResultThatConflictsWithRevivalReadiness(string option, int start, int hp, int target)
        {
            var rules = MonsterProgressionRules.Load();
            var recovery = MonsterRecoveryRules.EditorFallback();
            var injury = rules.Recruit("pending", option, start, actualBasePayment: 20);
            injury.Health = hp;
            injury.RevivalRequired = true;
            Assert.That(rules.TryAdvance(injury, option, target, recovery, out var rejected, out double debit),
                Is.EqualTo(MonsterProgressionRules.RevivalRounding));
            Assert.That(rejected, Is.Null);
            Assert.That(debit, Is.Zero);
            Assert.That(injury.Health, Is.EqualTo(hp));

            injury.Health = hp - 1;
            Assert.That(rules.TryAdvance(injury, option, target, recovery, out var partial, out _), Is.Null);
            Assert.That(partial.RevivalRequired, Is.True);
            injury.Health = 0;
            Assert.That(rules.TryAdvance(injury, option, target, recovery, out var defeated, out _), Is.Null);
            Assert.That(defeated.RevivalRequired, Is.True);
            Assert.That(defeated.Health, Is.Zero);
        }
    }
}
#endif
