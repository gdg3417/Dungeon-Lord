#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;

namespace DungeonBuilder.M0.Editor.DungeonSpatial
{
    // Precision Shot of the Crossbowman and Shield Brace of the Boneguard: once in a fight, and never wasted (Monsterology, step 3).
    public sealed partial class FineActualCombatTests
    {
        private const string Crossbow = Monster + "crossbowman", Guard = Monster + "boneguard", Shot = "ability.precision_shot", Brace = "ability.shield_brace";

        private static int HealthOf(string profile) => Progression.Combat.Resolve(profile, 1).MaxHealth;

        // Visitors of a higher level, so that a shield has something to save.
        private static Func<FineActualCombat.Binding, FineActualCombat.Binding> Visitors(int level) => actor => actor.Tactics != null ? actor :
            new FineActualCombat.Binding(actor.Id, actor.Profile, level, actor.Height, 0, actor.Attack, null);
        private static int Blow(string attacker, int level, int protection) => Progression.Combat.ResolveSpatialAttack(Progression.Combat.Resolve(attacker, level),
            Guard, Progression.Combat.Resolve(Guard, 1), 1000, 100, 0, protection).Damage;
        private static int VisitorLevel => Enumerable.Range(1, 20).First(level => Blow(Warrior, level, 0) > Blow(Warrior, level, 40));

        private static void Wound(FineMotion motion, string id, int health)
        {
            var actor = ((System.Collections.IDictionary)typeof(FineMotion).GetField("actors", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(motion))[id];
            actor.GetType().GetField("Health", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(actor, health);
        }

        [Test]
        public void ThePrecisionShotIsTheFirstShotThatTakesMoreAndComesOnlyOnce()
        {
            int plain = Damage(Crossbow, Warrior, 0), strong = Damage(Crossbow, Warrior, 75);
            Assert.That(strong, Is.GreaterThan(plain));
            // The wall gives the warrior something to strike, so that the visitors do not give up.
            var encounter = Small(new[] { ("a", Warrior, 10, 2), ("bow", Crossbow, 13, 2), ("wall", Bulwark, 9, 2) }, out var motion);
            var shots = Enumerable.Range(0, 5).SelectMany(_ => Endless(encounter, motion)).Where(hit => hit.Source == "bow").ToArray();
            Assert.That(shots.Select(hit => hit.Before - hit.After), Is.EqualTo(new[] { strong, plain, plain, plain, plain }));
            Assert.That(shots.Select(hit => (hit.Ability?.Id, hit.AbilityExtra)), Is.EqualTo(new[] { (Shot, strong - plain) }.Concat(Enumerable.Repeat(((string)null, 0), 4))));
            Assert.That(shots.All(hit => hit.Action != null && hit.Helper == null), Is.True, "It is an attack, not help.");
            Assert.That(Lasting(encounter), Is.EqualTo("bow:-1"));

            // One that falls anyway gets an ordinary shot. The strong one waits for somebody else.
            encounter = Small(new[] { ("a", "adventurer.class.mage", 10, 2), ("b", Warrior, 10, 3), ("bow", Crossbow, 13, 2) }, out motion, Harmless, weak: "a");
            var first = Round(encounter).Single(hit => hit.Source == "bow"); var next = Round(encounter).Single(hit => hit.Source == "bow");
            Assert.That((first.Target, first.After, first.Ability), Is.EqualTo(("a", 0, (MonsterAbility)null)));
            Assert.That((next.Target, next.Ability?.Id), Is.EqualTo(("b", Shot)));
        }

        // The help of a Shaman and the strong shot are added up. Each gets the damage that would be missing without it.
        [Test]
        public void HelpAndThePrecisionShotAreAddedUp()
        {
            var encounter = Small(new[] { ("a", Warrior, 10, 2), ("bow", Crossbow, 13, 2), ("shaman", Shaman, 13, 3) }, out _, Harmless);
            Assert.That(encounter.Begin(), Is.True);
            encounter.OpenDueRound(encounter.NextRoundAt.Value);
            encounter.Help("shaman", "bow");
            FineActualCombat.Hit shot = default;
            while (encounter.HasOpportunity)
                if (encounter.ApplyNextOpportunity(encounter.CompletedRounds, encounter.NextOpportunityIndex.Value) is FineActualCombat.Hit hit && hit.Source == "bow") shot = hit;
            int both = Damage(Crossbow, Warrior, 100);
            Assert.That((shot.Before - shot.After, shot.Helper, shot.Extra, shot.AbilityExtra), Is.EqualTo((both, "shaman", both - Damage(Crossbow, Warrior, 75), both - Damage(Crossbow, Warrior, 25))));
        }

        [Test]
        public void TheShieldComesOnceAtHalfHealthAndHoldsForThreeMoreRounds()
        {
            int level = VisitorLevel, plain = Blow(Warrior, level, 0), less = Blow(Warrior, level, 40), half = HealthOf(Guard) / 2;
            var encounter = Small(new[] { ("a", Warrior, 10, 2), ("guard", Guard, 9, 2) }, out var motion, Visitors(level));
            Assert.That(Endless(encounter, motion).Where(hit => hit.Source == "guard").All(hit => hit.Ability == null), Is.True, "It is healthy.");
            Wound(motion, "guard", half);
            var turns = new List<string>(); var blows = new List<(int, int)>();
            for (int round = 0; round < 7; round++)
            {
                bool before = encounter.IsHelped("guard", Brace);
                foreach (var hit in Endless(encounter, motion))
                    if (hit.Source == "guard")
                    {
                        turns.Add(hit.Action == null ? hit.Ability.Id : "attack"); before |= hit.Action == null;
                        if (hit.Action == null) Assert.That((hit.Target, hit.Before - hit.After), Is.EqualTo(("guard", 0)));
                    }
                    else blows.Add((hit.Before - hit.After, hit.Action.Prevented));
                Assert.That(encounter.IsHelped("guard", Brace), Is.EqualTo(round < 3), "round " + round);
                Assert.That(Lasting(encounter), Is.EqualTo(round < 3 ? "guard<guard:4 guard:-1" : "guard:-1"));
            }
            Assert.That(turns, Is.EqualTo(new[] { Brace }.Concat(Enumerable.Repeat("attack", 6))), "Once, in the place of an attack.");
            TestContext.WriteLine("level " + level + " " + string.Join(" ", blows));
            Assert.That(blows.Count(blow => blow.Item2 > 0), Is.InRange(3, 4));
            Assert.That(blows.All(blow => blow == (blow.Item2 > 0 ? (less, plain - less) : (plain, 0))), Is.True);
        }

        // Not when nothing would be saved, and not when nobody can reach it.
        [Test]
        public void TheShieldIsNotWasted()
        {
            foreach (var (what, x, level, health) in new[] { ("it falls with one health either way", 9, VisitorLevel, 1), ("too weak a blow", 9, 1, HealthOf(Guard) / 2), ("out of reach", 7, VisitorLevel, HealthOf(Guard) / 2) })
            {
                if (what == "too weak a blow" && VisitorLevel == 1) continue;
                var encounter = Small(new[] { ("a", Warrior, 10, 2), ("guard", Guard, x, 2), ("bow", Crossbow, 13, 2) }, out var motion, Visitors(level));
                Wound(motion, "guard", health);
                for (int round = 0; round < 2; round++)
                    Assert.That(Endless(encounter, motion).Any(hit => hit.Ability?.Id == Brace), Is.False, what);
            }
        }

        // The mark that an ability was used survives every reopening, so it never comes twice.
        [Test]
        public void AFightWithBothAbilitiesIsTheSameAfterEveryReopening()
        {
            var actors = new[] { ("a", Warrior, 10, 2), ("b", Warrior, 11, 2), ("bow", Crossbow, 13, 2), ("guard", Guard, 9, 2), ("shaman", Shaman, 13, 3) };
            var change = Visitors(VisitorLevel);
            var whole = Fight(false, out var closed); var parts = Fight(true, out var reopened);
            TestContext.WriteLine(string.Join("\n", whole));
            CollectionAssert.AreEqual(whole, parts); CollectionAssert.AreEqual(closed, reopened);
            string all = string.Join(" ", whole);
            Assert.That(all, Does.Contain("bow:-1").And.Contain("guard<guard:"));

            List<string> Fight(bool reopen, out byte[] end)
            {
                var told = new List<string>();
                var encounter = Small(actors, out var motion, change);
                Wound(motion, "guard", HealthOf(Guard) / 2);
                end = null;
                for (int round = 0; round < 12 && encounter.Status == FineCombatStatus.Active; round++)
                {
                    var bodies = Bodies(motion, actors);
                    told.Add(Tell(Round(encounter)) + " | " + Lasting(encounter));
                    end = encounter.CaptureConfirmedRoot();
                    if (reopen && encounter.Status == FineCombatStatus.Active) encounter = Reopen(end, ref motion, bodies, actors, change);
                }
                return told;
            }
        }

        [Test]
        public void ADamagedMarkOrShieldIsRefused()
        {
            var actors = new[] { ("a", Warrior, 10, 2), ("bow", Crossbow, 13, 2), ("guard", Guard, 9, 2), ("shaman", Shaman, 13, 3) };
            var encounter = Small(actors, out var motion, Harmless);
            Round(encounter);
            var bodies = Bodies(motion, actors);
            (string, string, string, int)[] none = Array.Empty<(string, string, string, int)>(), up = { ("guard", Brace, "guard", 2) };
            foreach (var (effects, marks) in new[] { (none, new[] { ("bow", -1) }), (up, new[] { ("bow", -1), ("guard", -1) }), (none, new[] { ("guard", -1) }) })
                Assert.DoesNotThrow(() => Try(effects, marks));
            foreach (var (what, effects, marks) in new[] {
                ("a shield without its mark", up, new[] { ("bow", -1) }), ("a shield on a friend", new[] { ("bow", Brace, "guard", 2) }, new[] { ("guard", -1) }),
                ("a shield that lasts too long", new[] { ("guard", Brace, "guard", 4) }, new[] { ("guard", -1) }), ("a shot that lasts", new[] { ("bow", Shot, "bow", 2) }, new[] { ("bow", -1) }),
                ("a round instead of the mark", none, new[] { ("bow", 2) }), ("a mark for one that may help again", none, new[] { ("shaman", -1) }), ("another mark", none, new[] { ("bow", -2) }) })
                Assert.Throws<InvalidDataException>(() => Try(effects, marks), what);

            void Try((string, string, string, int)[] effects, (string, int)[] marks)
            {
                var copy = motion; byte[] saved = encounter.CaptureConfirmedRoot();
                Reopen(saved.Take(saved.Length - Tail(encounter).Length).Concat(RunCheckpointCodec.Bytes(writer =>
                {
                    writer.Write(effects.Length);
                    foreach (var (friend, id, source, last) in effects) { writer.Write(friend); writer.Write(id); writer.Write(source); writer.Write(last); }
                    writer.Write(marks.Length);
                    foreach (var (id, first) in marks) { writer.Write(id); writer.Write(first); }
                    writer.Write(0); writer.Write(false);
                })).ToArray(), ref copy, bodies, actors, Harmless);
            }
        }
    }
}
#endif
