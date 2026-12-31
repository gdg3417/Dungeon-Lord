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
    // The saved classes, payments, latest visits and achievement counts of the monsters (step 2 design, section 3.1).
    public class MonsterClassSaveTests
    {
        const string Archer = "combat.profile.monster.goblin_archer", Rogue = "combat.profile.monster.goblin_rogue",
            Warrior = "combat.profile.monster.skeleton_warrior", ArcherHits = "achievement.goblin_archer.damaging_hits",
            WarriorDamage = "achievement.skeleton_warrior.damage_survived";
        static readonly SpatialSerializedInputLimits Limits = new SpatialSerializedInputLimits(65536, 4096, 1024, 4096, 8);

        static MonsterRecoveryRules Rules() => MonsterRecoveryRules.CaptureBound(PhaseSixA4Tests.Eligible().Configuration,
            UnityEngine.Resources.Load<UnityEngine.TextAsset>("monster_recovery").bytes, MonsterProgressionRules.Load(),
            Encoding.UTF8.GetBytes("{\"FormatVersion\":1,\"OptionalFunding\":\"usable_mana_only\"}"));

        static DetachedCanonicalSpatialSaveState Dungeon() => new DetachedCanonicalSpatialSaveState { LifecycleAndOwnership = new StructuralLifecycleAndOwnershipState {
            ReturnedContents = new[] { ("m.0", MvpDungeonPlacementIds.GoblinOptionId), ("m.1", MvpDungeonPlacementIds.SkeletonOptionId), ("m.2", MvpDungeonPlacementIds.ZombieOptionId) }
                .Select(item => new ReturnedStructuralContent { AssignmentId = item.Item1, CategoryId = MvpDungeonPlacementIds.MonsterCategoryId, OptionId = item.Item2 }).ToArray() } };

        // An Archer that was a Rogue before, a Skeleton Warrior and a plain Zombie that met nobody.
        static MonsterContinuityState Monsters() => new MonsterContinuityState(new[] {
            new MonsterContinuityRecord("m.0", 1, 6, false, new MonsterInvestment(10, 1, new double[0], new[] { new ProfilePayment(Archer, 12), new ProfilePayment(Rogue, 12) }),
                false, Archer, new MonsterVisit(3, 5, 9, 11, 2, 0, 0, NoAttackReason.None)),
            new MonsterContinuityRecord("m.1", 1, 14, false, new MonsterInvestment(20, 1, new double[0], new[] { new ProfilePayment(Warrior, 15) }), false, Warrior,
                new MonsterVisit(4, 0, 0, 0, 0, 0, 0, NoAttackReason.NobodyInReach)),
            new MonsterContinuityRecord("m.2", 1, 17, false, new MonsterInvestment(30, 1, new double[0])) },
            true, true, new[] { new MonsterAchievement(ArcherHits, 29), new MonsterAchievement(WarriorDamage, 80) });

        static string Write(MonsterContinuityState state) { var writer = new ContractJsonWriter(Limits); MonsterContinuity.Write(writer, state); return Encoding.UTF8.GetString(writer.Finish()); }

        static bool Read(string text, out MonsterContinuityState state)
        {
            state = null;
            return ContractJson.TryParse(Encoding.UTF8.GetBytes(text), Limits, new SpatialIssueCollector(8), out var node) &&
                MonsterContinuity.TryRead(node, 165, out state, hasInvestment: true, hasProfiles: true) &&
                MonsterContinuity.Valid(state, Dungeon(), Rules(), 165) && Write(state) == text;
        }

        [Test]
        public void ClassesVisitsAndAchievementsAreReadAsTheyWereWritten()
        {
            string text = Write(Monsters());
            StringAssert.StartsWith("{\"FormatVersion\":4,", text);
            Assert.That(Read(text, out var read), Is.True);
            Assert.That(read.Records.Select(record => record.ActiveProfile), Is.EqualTo(new[] { Archer, Warrior, null }));
            Assert.That(read.Records[0].LatestVisit.Numbers, Is.EqualTo(new[] { 3, 5, 9, 11, 2, 0, 0, 0 }));
            Assert.That(read.Records[2].LatestVisit, Is.Null);
            Assert.That(Write(read.Copy()), Is.EqualTo(text));
            Assert.That(read.Find("m.1"), Is.SameAs(read.Records[1])); Assert.That(read.Find("m.9"), Is.Null);
            // A party keeps the monsters as it met them, without what the dungeon remembers.
            var party = read.ForParty();
            Assert.That(party.Records.Select(record => (record.ActiveProfile, record.LatestVisit)), Is.EqualTo(new (string, MonsterVisit)[] { (Archer, null), (Warrior, null), (null, null) }));
            Assert.That(party.Achievements, Is.Empty); Assert.That(party.HasProfiles, Is.True);
            Assert.That(party.Records[0].Investment.Profiles.Count, Is.EqualTo(2));
        }

        // Each once damaged or impossible. The second text stands for the first one, which must be there.
        [TestCase("\"FormatVersion\":4", "\"FormatVersion\":3")]
        [TestCase("\"ActiveProfile\":\"combat.profile.monster.goblin_archer\"", "\"ActiveProfile\":\"combat.profile.monster.goblin_shaman\"")] // Never paid.
        [TestCase("\"ActiveProfile\":\"combat.profile.monster.goblin_archer\"", "\"ActiveProfile\":\"combat.profile.monster.skeleton_warrior\"")] // Another kind.
        [TestCase("\"ActiveProfile\":\"combat.profile.monster.goblin_archer\"", "\"ActiveProfile\":\"placement.option.monster.goblin\"")] // Plain has no name.
        [TestCase("\"ActiveProfile\":\"combat.profile.monster.goblin_archer\"", "\"ActiveProfile\":null")]
        [TestCase("{\"Id\":\"combat.profile.monster.goblin_rogue\"", "{\"Id\":\"combat.profile.monster.goblin_nobody\"")]
        [TestCase("{\"Id\":\"combat.profile.monster.goblin_rogue\"", "{\"Id\":\"combat.profile.monster.zombie_ravager\"")]
        [TestCase("{\"Id\":\"combat.profile.monster.goblin_rogue\"", "{\"Id\":\"combat.profile.monster.hobgoblin\"")]
        [TestCase("{\"Id\":\"combat.profile.monster.goblin_rogue\"", "{\"Id\":\"combat.profile.monster.goblin_archer\"")] // Twice.
        [TestCase("{\"Id\":\"combat.profile.monster.goblin_archer\"", "{\"Id\":\"combat.profile.monster.goblin_spearman\"")] // Wrong order.
        [TestCase("\"Mana\":15", "\"Mana\":0")]
        [TestCase("\"Mana\":15", "\"Mana\":-15")]
        [TestCase("\"Mana\":15", "\"Mana\":1e999")]
        [TestCase("\"Mana\":15", "\"Mana\":\"15\"")]
        [TestCase("[3,5,9,11,2,0,0,0]", "[3,5,9,11,2,0,0]")]
        [TestCase("[3,5,9,11,2,0,0,0]", "[3,5,9,11,2,0,0,0,0]")]
        [TestCase("[3,5,9,11,2,0,0,0]", "[0,5,9,11,2,0,0,0]")]
        [TestCase("[3,5,9,11,2,0,0,0]", "[3,5,9,-1,2,0,0,0]")]
        [TestCase("[3,5,9,11,2,0,0,0]", "[3,5,9,11,2,0,0,3]")] // An unknown reason.
        [TestCase("[3,5,9,11,2,0,0,0]", "[3,5,9,1.5,2,0,0,0]")]
        [TestCase("\"Count\":29", "\"Count\":0")]
        [TestCase("\"Count\":29", "\"Count\":31")] // More than it needs.
        [TestCase("\"Count\":29", "\"Count\":-1")]
        [TestCase("achievement.skeleton_warrior.damage_survived", "achievement.nobody")]
        [TestCase("achievement.skeleton_warrior.damage_survived", "achievement.goblin_archer.damaging_hits")]
        [TestCase("{\"Id\":\"achievement.goblin_archer.damaging_hits\",\"Count\":29},{\"Id\":\"achievement.skeleton_warrior.damage_survived\",\"Count\":80}",
            "{\"Id\":\"achievement.skeleton_warrior.damage_survived\",\"Count\":80},{\"Id\":\"achievement.goblin_archer.damaging_hits\",\"Count\":29}")]
        [TestCase(",\"Achievements\":[", ",\"Achievement\":[")]
        [TestCase("\"Health\":6", "\"Health\":8")] // A plain Goblin has 8, an Archer never more than 6.
        public void ADamagedOrImpossibleEntryIsRefused(string from, string to)
        {
            string text = Write(Monsters());
            int at = text.IndexOf(from, StringComparison.Ordinal);
            Assert.That(at, Is.GreaterThanOrEqualTo(0), from);
            Assert.That(Read(text, out _), Is.True);
            Assert.That(Read(text.Substring(0, at) + to + text.Substring(at + from.Length), out _), Is.False);
        }

        [Test]
        public void AnOlderFormatHoldsNoClass()
        {
            var plain = new MonsterContinuityState(Monsters().Records.Skip(2).ToArray(), true, true);
            StringAssert.StartsWith("{\"FormatVersion\":3,", Write(plain));
            var dungeon = Dungeon();
            Assert.That(MonsterContinuity.Valid(new MonsterContinuityState(Monsters().Records, true, true), dungeon, Rules(), 165), Is.False);
            Assert.Throws<ArgumentException>(() => new MonsterContinuityState(plain.Records, true, false, new MonsterAchievement[0]));
        }

        // The class decides the values, in health, in the mana that is held back, and when the level rises. Selling returns 80 percent.
        [Test]
        public void AClassKeepsItsValuesThroughALevelAndCountsInTheRefund()
        {
            var rules = Rules(); var progression = rules.Progression; var archer = Monsters().Records[0];
            const string goblin = MvpDungeonPlacementIds.GoblinOptionId;
            Assert.That(rules.MaximumHealth(goblin, archer), Is.EqualTo(6));
            Assert.That(MonsterContinuity.RequiredReserve(goblin, rules, archer), Is.EqualTo((long)rules.ReadinessForMaximum(6) * rules.ManaPerHealth));
            Assert.That(progression.RetirementRefund(archer.Investment), Is.EqualTo((double)(10 + .8m * 24)));
            archer.Health = 3;
            Assert.That(progression.TryAdvance(archer, goblin, 5, rules, out var advanced, out double charge), Is.Null);
            int maximum = progression.Combat.Resolve(Archer, 5).MaxHealth;
            Assert.That((charge, advanced.ActiveProfile, advanced.LatestVisit), Is.EqualTo((14d, Archer, archer.LatestVisit)));
            Assert.That(advanced.Health, Is.EqualTo((3 * maximum + 3) / 6));
            Assert.That(advanced.Investment.Profiles.Select(paid => (paid.Id, paid.Mana)), Is.EqualTo(new[] { (Archer, 12d), (Rogue, 12d) }));
            Assert.That(progression.RetirementRefund(advanced.Investment), Is.EqualTo((double)(10 + .8m * 38)));
        }

        // The size and the speed belong to the kind. One that differs would stand in the wrong place. Only a form can be taller.
        [Test]
        public void EveryClassHasTheBodyOfItsKind()
        {
            var progression = MonsterProgressionRules.Load();
            string rows = System.Text.RegularExpressions.Regex.Replace(System.IO.File.ReadAllText(
                "Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json"), "\\s", "");
            string Body(string id) => System.Text.RegularExpressions.Regex.Match(rows,
                "\"Id\":\"" + System.Text.RegularExpressions.Regex.Escape(id) + "\",\"Kind\":\"Actor\",\"ProfileId\":\"\",\"Values\":\\[([0-9,]+)\\]").Groups[1].Value;
            string Size(string id) => string.Join(",", Body(id).Split(',').Take(3));
            foreach (string kind in progression.Combat.EnabledMonsterIds.Where(progression.IsKind))
            foreach (string profile in progression.ClassesOf(kind))
            { Assert.That(Body(kind), Is.Not.Empty); Assert.That(Body(profile), Is.EqualTo(progression.FormOf(profile) == null ? Body(kind) : Size(kind) + ",24,18"), profile); }
        }
    }
}
#endif
