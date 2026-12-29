#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;

namespace DungeonBuilder.M0.Editor.DungeonSpatial
{
    // Whom the Shaman helps, when it attacks instead, and what its help does (Monsterology, step 2).
    public sealed partial class FineActualCombatTests
    {
        private const string Ravager = Monster + "zombie_ravager", Goblin = "placement.option.monster.goblin",
            Warrior = "adventurer.class.warrior";

        // Adventurers who hurt nobody, so that only the monsters matter.
        private static FineActualCombat.Binding Harmless(FineActualCombat.Binding actor) => actor.Tactics != null ? actor :
            new FineActualCombat.Binding(actor.Id, actor.Profile, 1, actor.Height, 0, new FineAttackProfile(FineDeliveryKind.Melee, 6, 12, 100), null);

        private static int Damage(string attacker, string target, int help) => Progression.Combat.ResolveSpatialAttack(Progression.Combat.Resolve(attacker, 1),
            target, Progression.Combat.Resolve(target, 1), 1000, 100, help).Damage;

        private static string Tell(IEnumerable<FineActualCombat.Hit> hits) => string.Join(" ", hits.Select(hit => hit.Source +
            (hit.Ability != null ? "+" + hit.Target : ">" + hit.Target + ":" + (hit.Before - hit.After) + (hit.Helper == null ? "" : "(" + hit.Helper + " " + hit.Extra + ")"))));

        // It stands behind, helps the strongest friend of any family, and that friend hits harder in this round and in the next.
        // The Shaman waits one round and attacks in between. A defeated or missing friend changes nothing for the others.
        [Test]
        public void TheShamanHelpsTheStrongestFriendEverySecondRound()
        {
            int plain = Damage(Ravager, Warrior, 0), helped = Damage(Ravager, Warrior, 25), bone = Damage(Skeleton, Warrior, 25), cast = Damage(Shaman, Warrior, 0);
            Assert.That(helped, Is.GreaterThan(plain)); Assert.That(helped, Is.GreaterThan(bone)); Assert.That(bone, Is.GreaterThan(Damage(Skeleton, Warrior, 0)));
            var encounter = Small(new[] { ("a", Warrior, 10, 2), ("bones", Skeleton, 10, 3), ("rager", Ravager, 9, 2), ("shaman", Shaman, 13, 2) }, Harmless);
            var first = Round(encounter);
            var help = first.Single(hit => hit.Ability != null);
            Assert.That((help.Source, help.Target, help.Ability.Id, help.Action, help.Before - help.After), Is.EqualTo(("shaman", "rager", Support, (TypedAttack)null, 0)));
            var blow = first.Single(hit => hit.Source == "rager");
            Assert.That((blow.Before - blow.After, blow.Helper, blow.Extra), Is.EqualTo((helped, "shaman", helped - plain)));
            Assert.That(first.Single(hit => hit.Source == "bones").Helper, Is.Null);
            var second = Round(encounter);
            Assert.That(second.Single(hit => hit.Source == "shaman").Target, Is.EqualTo("a"), "It waits, so it attacks.");
            Assert.That(second.Count(hit => hit.Ability != null), Is.Zero);
            if (second.SingleOrDefault(hit => hit.Source == "rager") is var again && again.Source != null && again.After > 0)
                Assert.That((again.Before - again.After, again.Helper), Is.EqualTo((helped, "shaman")));
        }

        // Who acts before the Shaman gets one stronger hit, who acts after it gets two.
        [TestCase(Goblin, 1)]
        [TestCase(Monster + "goblin_spearman", 1)]
        [TestCase(Skeleton, 2)]
        [TestCase(Ravager, 2)]
        public void HelpReachesOneOrTwoHits(string friend, int expected)
        {
            string target = Progression.Combat.AdventurerIds.Where(id => Damage(friend, id, 25) > Damage(friend, id, 0))
                .OrderByDescending(id => Progression.Combat.Resolve(id, 1).MaxHealth).First();
            var encounter = Small(new[] { ("a", target, 10, 2), ("friend", friend, 9, 2), ("shaman", Shaman, 13, 2) }, Harmless);
            var hits = new List<FineActualCombat.Hit>();
            // From the third round on it may help again.
            for (int round = 0; round < 2 && encounter.Status == FineCombatStatus.Active; round++) hits.AddRange(Round(encounter));
            TestContext.WriteLine(target + ": " + Tell(hits));
            Assert.That(hits.Count(hit => hit.Ability != null), Is.EqualTo(1));
            Assert.That(hits.Count(hit => hit.Source == "friend" && hit.Helper == "shaman"), Is.EqualTo(expected), Tell(hits));
        }

        // Nobody gains: out of its reach, behind a wall, no target of their own, or too little to add a whole health point.
        [Test]
        public void TheShamanAttacksWhenItsHelpWouldAddNothing()
        {
            foreach (var (what, shaman, friend, profile, wall) in new[] {
                ("too weak to gain", 13, 9, Bulwark, (int?)null), ("a friend without a target", 13, 7, Ravager, null) })
            {
                var encounter = Small(new[] { ("a", Warrior, 10, 2), ("friend", profile, friend, 2), ("shaman", Shaman, shaman, 2) }, Harmless, wall: wall);
                for (int round = 0; round < 2; round++)
                {
                    var hits = Round(encounter);
                    Assert.That(hits.Single(hit => hit.Source == "shaman").Target, Is.EqualTo("a"), what);
                    Assert.That(encounter.MayHelp("shaman"), Is.True, what);
                }
            }
            // 17 feet away, and behind a wall: it reaches neither its friend nor the visitor.
            foreach (var (shaman, wall) in new[] { (19, (int?)null), (13, 12) })
                Assert.That(Round(Small(new[] { ("a", Warrior, 3, 2), ("friend", Ravager, 2, 2), ("shaman", Shaman, shaman, 2) }, Harmless, wall: wall))
                    .Select(hit => hit.Source), Is.EqualTo(new[] { "friend" }));
        }

        [Test]
        public void TwoShamansDoNotHelpTheSameHit()
        {
            var actors = new[] { ("a", Warrior, 10, 2), ("one", Ravager, 9, 2), ("shaman", Shaman, 13, 2), ("shaman2", Shaman, 13, 3) };
            var hits = Round(Small(actors, Harmless));
            // The second one makes the next attack of the first one stronger: that one waits now, so it will attack.
            CollectionAssert.AreEquivalent(new[] { "one", "shaman" }, hits.Where(hit => hit.Ability != null).Select(hit => hit.Target), Tell(hits));
            hits = Round(Small(actors.Append(("two", Ravager, 10, 1)).ToArray(), Harmless));
            CollectionAssert.AreEquivalent(new[] { "one", "two" }, hits.Where(hit => hit.Ability != null).Select(hit => hit.Target), Tell(hits));
        }

        // The same fight twice: once without a break, and once saved and opened again after every round. With help that lasts and a
        // Shaman that waits, with one that may help but attacks, with one that falls while its help lasts, and with a friend that falls.
        [TestCase("helps", Ravager, null)]
        [TestCase("attacks", Bulwark, null)]
        [TestCase("falls", Ravager, "shaman")]
        [TestCase("friend", Ravager, "tank")]
        public void AFightWithHelpIsTheSameAfterEveryReopening(string what, string friend, string weak)
        {
            // Near enough to be struck only when it shall fall.
            var actors = new[] { ("a", Warrior, 10, 2), ("tank", friend, 9, 2), ("shaman", Shaman, what == "falls" ? 11 : 13, 2) };
            var whole = Fight(false, out var closed); var parts = Fight(true, out var reopened);
            TestContext.WriteLine(string.Join("\n", whole));
            CollectionAssert.AreEqual(whole, parts);
            CollectionAssert.AreEqual(closed, reopened);
            string all = string.Join(" ", whole);
            Assert.That(all.Contains("shaman+tank"), Is.EqualTo(what != "attacks"), all);
            Assert.That(all, Does.Contain(what == "falls" ? "shaman:1" : what == "friend" ? "tank:1" : "shaman>a"));
            if (what == "falls") Assert.That(whole.Any(round => round.Contains("| tank<shaman") && !round.Contains(" shaman:")), Is.True, "Its help stays.");

            List<string> Fight(bool reopen, out byte[] end)
            {
                var told = new List<string>();
                var encounter = Small(actors, out var motion, weak: weak);
                end = null;
                for (int round = 0; round < 12 && encounter.Status == FineCombatStatus.Active; round++)
                {
                    var bodies = Bodies(motion, actors);
                    told.Add(Tell(Round(encounter)) + " | " + Lasting(encounter));
                    end = encounter.CaptureConfirmedRoot();
                    if (reopen && encounter.Status == FineCombatStatus.Active) encounter = Reopen(end, ref motion, bodies, actors);
                }
                return told;
            }
        }
    }
}
#endif
