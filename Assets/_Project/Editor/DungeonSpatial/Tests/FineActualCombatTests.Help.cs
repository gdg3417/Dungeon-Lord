#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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

        // A fight in which nobody falls: after every blow everybody is healthy again.
        private static FineActualCombat.Hit[] Endless(FineActualCombat encounter, FineMotion motion)
        {
            if (encounter.NextRoundAt == null) Assert.That(encounter.Begin(), Is.True);
            var hits = new List<FineActualCombat.Hit>();
            encounter.OpenDueRound(encounter.NextRoundAt.Value);
            var actors = ((System.Collections.IDictionary)typeof(FineMotion).GetField("actors", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(motion)).Values.Cast<object>().ToArray();
            var health = actors[0].GetType().GetField("Health", BindingFlags.Instance | BindingFlags.NonPublic);
            var full = actors.Select(health.GetValue).ToArray();
            while (encounter.HasOpportunity)
            {
                if (encounter.ApplyNextOpportunity(encounter.CompletedRounds, encounter.NextOpportunityIndex.Value) is FineActualCombat.Hit hit) hits.Add(hit);
                for (int index = 0; index < actors.Length; index++) health.SetValue(actors[index], full[index]);
            }
            encounter.CloseDueRound();
            return hits.ToArray();
        }

        // First it helps every friend once, the strongest first, whatever the family. Then it attacks, until help has worn off.
        [Test]
        public void TheShamanHelpsEveryFriendOnceAndThenAttacksUntilHelpWearsOff()
        {
            int plain = Damage(Ravager, Warrior, 0), helped = Damage(Ravager, Warrior, 25);
            Assert.That(helped, Is.GreaterThan(plain)); Assert.That(helped, Is.GreaterThan(Damage(Skeleton, Warrior, 25)));
            var encounter = Small(new[] { ("a", Warrior, 10, 2), ("bones", Skeleton, 10, 3), ("rager", Ravager, 9, 2), ("corpse", Monster + "zombie", 10, 1), ("shaman", Shaman, 13, 2) },
                out var motion, Helping(3, 0));
            var turns = new List<string>();
            for (int round = 0; round < 9; round++)
            {
                var hits = Endless(encounter, motion);
                var turn = hits.Single(hit => hit.Source == "shaman");
                if (turn.Ability != null) Assert.That((turn.Ability.Id, turn.Action, turn.Before - turn.After), Is.EqualTo((Support, (TypedAttack)null, 0)));
                turns.Add(turn.Target);
                var blow = hits.Single(hit => hit.Source == "rager");
                Assert.That((blow.Before - blow.After, blow.Helper, blow.Extra), Is.EqualTo((helped, "shaman", helped - plain)), "round " + round);
            }
            TestContext.WriteLine(string.Join(" ", turns));
            Assert.That(turns[0], Is.EqualTo("rager"));
            CollectionAssert.AreEquivalent(new[] { "bones", "rager", "corpse" }, turns.Take(3));
            CollectionAssert.AreEqual(turns.Take(3).Append("a").Concat(turns.Take(3)).Append("a").Append("rager"), turns);
        }

        // Who acts before the Shaman has already attacked, so one hit less becomes stronger.
        [TestCase(Goblin, 3)]
        [TestCase(Monster + "goblin_spearman", 3)]
        [TestCase(Skeleton, 4)]
        [TestCase(Ravager, 4)]
        public void HelpReachesTheHitsOfItsRounds(string friend, int expected)
        {
            string target = Progression.Combat.AdventurerIds.First(id => Damage(friend, id, 25) > Damage(friend, id, 0));
            var encounter = Small(new[] { ("a", target, 10, 2), ("friend", friend, 9, 2), ("shaman", Shaman, 13, 2) }, out var motion, Helping(3, 0));
            var hits = new List<FineActualCombat.Hit>();
            for (int round = 0; round < 4; round++) hits.AddRange(Endless(encounter, motion));
            TestContext.WriteLine(target + ": " + Tell(hits));
            Assert.That(hits.Count(hit => hit.Ability != null), Is.EqualTo(1));
            Assert.That(hits.Count(hit => hit.Source == "shaman" && hit.Target == "a"), Is.EqualTo(3), "In between it attacks.");
            Assert.That(hits.Count(hit => hit.Source == "friend" && hit.Helper == "shaman"), Is.EqualTo(expected), Tell(hits));
            Assert.That(Endless(encounter, motion).Single(hit => hit.Source == "shaman").Target, Is.EqualTo("friend"), "Its help has worn off.");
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
        public void TwoShamansShareTheirFriendsAndThenHelpEachOther()
        {
            var actors = new[] { ("a", Warrior, 10, 2), ("one", Ravager, 9, 2), ("shaman", Shaman, 13, 2), ("shaman2", Shaman, 13, 3) };
            var encounter = Small(actors, out var motion, Helping(3, 0));
            CollectionAssert.AreEqual(new[] { "shaman+one", "shaman2+shaman" }, Helps(Endless(encounter, motion)), "The first one has nobody left, so it will attack.");
            CollectionAssert.AreEqual(new[] { "shaman+shaman2" }, Helps(Endless(encounter, motion)));
            CollectionAssert.IsEmpty(Helps(Endless(encounter, motion)), "Everybody has help.");
            encounter = Small(actors.Append(("two", Ravager, 10, 1)).ToArray(), out motion, Helping(3, 0));
            CollectionAssert.AreEquivalent(new[] { "one", "two" }, Endless(encounter, motion).Where(hit => hit.Ability != null).Select(hit => hit.Target));
            static string[] Helps(IEnumerable<FineActualCombat.Hit> hits) => hits.Where(hit => hit.Ability != null).Select(hit => hit.Source + "+" + hit.Target).ToArray();
        }

        // The same fight twice: once without a break, and once saved and opened again after every round. With help that lasts and a
        // Shaman that waits, with one that may help but attacks, with one that falls while its help lasts, and with a friend that falls.
        [TestCase("helps", Ravager, null)]
        [TestCase("attacks", Bulwark, null)]
        [TestCase("falls", Ravager, "shaman")]
        [TestCase("friend", Ravager, "tank")]
        [TestCase("many", Ravager, null)]
        public void AFightWithHelpIsTheSameAfterEveryReopening(string what, string friend, string weak)
        {
            // Near enough to be struck only when it shall fall.
            var actors = new[] { ("a", Warrior, 10, 2), ("tank", friend, 9, 2), ("shaman", Shaman, what == "falls" ? 11 : 13, 2) };
            if (what == "many") actors = actors.Append(("bones", Skeleton, 10, 3)).Append(("corpse", Monster + "zombie", 10, 1)).Append(("b", Warrior, 11, 2)).ToArray();
            var whole = Fight(false, out var closed); var parts = Fight(true, out var reopened);
            TestContext.WriteLine(string.Join("\n", whole));
            CollectionAssert.AreEqual(whole, parts);
            CollectionAssert.AreEqual(closed, reopened);
            string all = string.Join(" ", whole);
            Assert.That(all.Contains("shaman+tank"), Is.EqualTo(what != "attacks"), all);
            Assert.That(all, Does.Contain(what == "falls" ? "shaman:1" : what == "friend" ? "tank:1" : what == "many" ? "shaman+bones" : "shaman>a"));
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
