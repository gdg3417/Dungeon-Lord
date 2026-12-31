#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;

namespace DungeonBuilder.M0.Editor.DungeonSpatial
{
    // Rallying Order of the Hobgoblin Warlord, Dread Presence of the Wight Lord, and which fights count as shared (Monsterology, step 4).
    public sealed partial class FineActualCombatTests
    {
        private const string Warlord = Monster + "hobgoblin_warlord", WightLord = Monster + "wight_lord", Hobgoblin = Monster + "hobgoblin",
            Crusher = Monster + "bugbear_crusher", Order = "ability.rallying_order", Dread = "ability.dread_presence";

        // The level at which fear takes something from a blow of a warrior on this monster.
        private static int FearLevel(string target) => Enumerable.Range(1, 20).First(level => Feared(target, level, 0) > Feared(target, level, -25));
        private static int Feared(string target, int level, int fear) => Progression.Combat.ResolveSpatialAttack(Progression.Combat.Resolve(Warrior, level),
            target, Progression.Combat.Resolve(target, 1), 1000, 100, fear).Damage;

        // The first attackers and the mark at the end of a saved fight.
        private static (string[] First, bool Counted) Shared(FineActualCombat encounter)
        {
            using var reader = new BinaryReader(new MemoryStream(Tail(encounter)));
            for (int left = reader.ReadInt32(); left > 0; left--) { reader.ReadString(); reader.ReadString(); reader.ReadString(); reader.ReadInt32(); }
            for (int left = reader.ReadInt32(); left > 0; left--) { reader.ReadString(); reader.ReadInt32(); }
            var first = new List<string>();
            for (int left = reader.ReadInt32(); left > 0; left--) first.Add(reader.ReadString() + "<" + reader.ReadString());
            return (first.ToArray(), reader.ReadBoolean());
        }

        // The Warlord stands out of every reach and still helps the whole room, but only its own group. Two more rounds, then three rounds of waiting.
        [Test]
        public void TheRallyingOrderHelpsAllGoblinoidsOfTheRoomAndThenWaits()
        {
            int plain = Damage(Crusher, Warrior, 0), helped = Damage(Crusher, Warrior, 25);
            Assert.That(helped, Is.GreaterThan(plain));
            var encounter = Small(new[] { ("a", Warrior, 10, 2), ("bones", Skeleton, 10, 3), ("crusher", Crusher, 9, 2), ("far", Goblin, 2, 1), ("lord", Warlord, 16, 2) }, out var motion);
            var uses = new List<int>();
            for (int round = 0; round < 9; round++)
            {
                var hits = Endless(encounter, motion);
                foreach (var use in hits.Where(hit => hit.Source == "lord"))
                {
                    Assert.That((use.Ability.Id, use.Target, use.Action, use.Before - use.After), Is.EqualTo((Order, "lord", (TypedAttack)null, 0)));
                    uses.Add(round);
                    CollectionAssert.AreEquivalent(new[] { "crusher", "far" }, encounter.Helped(), "Not itself, and not the Skeleton.");
                }
                Assert.That(hits.Where(hit => hit.Source == "bones").All(hit => hit.Helps.Length == 0), Is.True);
                var blow = hits.Single(hit => hit.Source == "crusher");
                bool first = hits.TakeWhile(hit => hit.Source != "lord").Any(hit => hit.Source == "crusher");
                bool helps = round % 4 == 3 ? false : round % 4 != 0 || !first;
                Assert.That((blow.Before - blow.After, blow.Helper, blow.Extra), Is.EqualTo(helps ? (helped, "lord", helped - plain) : (plain, null, 0)), "round " + round);
            }
            Assert.That(uses, Is.EqualTo(new[] { 0, 4, 8 }));
        }

        // Nobody of its group would hit harder: then it attacks, if somebody is in its reach.
        [Test]
        public void TheRallyingOrderIsNotWasted()
        {
            foreach (var (what, friend, x) in new[] { ("another family", Skeleton, 9), ("nobody in reach", Crusher, 5) })
            {
                var encounter = Small(new[] { ("a", Warrior, 10, 2), ("friend", friend, x, 2), ("lord", Warlord, 11, 2) }, out var motion, Harmless);
                for (int round = 0; round < 3; round++)
                {
                    var turn = Endless(encounter, motion).Single(hit => hit.Source == "lord");
                    Assert.That((turn.Target, turn.Ability), Is.EqualTo(("a", (MonsterAbility)null)), what);
                }
                Assert.That(encounter.MayHelp("lord"), Is.True, what);
                Assert.That(Lasting(encounter), Is.Empty, what);
            }
        }

        // Two Warlords never add up. The second one takes over when the order of the first is over.
        [Test]
        public void TwoWarlordsTakeTurnsAndNeverAddUp()
        {
            var encounter = Small(new[] { ("a", Warrior, 10, 2), ("crusher", Crusher, 9, 2), ("lord", Warlord, 16, 2), ("lord2", Warlord, 16, 3) }, out var motion);
            int helped = Damage(Crusher, Warrior, 25);
            var uses = new List<string>();
            for (int round = 0; round < 8; round++)
            {
                var hits = Endless(encounter, motion);
                uses.AddRange(hits.Where(hit => hit.Ability != null).Select(hit => round + hit.Source));
                foreach (var blow in hits.Where(hit => hit.Source == "crusher"))
                { Assert.That(blow.Helps.Length, Is.LessThanOrEqualTo(1)); Assert.That(blow.Before - blow.After, Is.LessThanOrEqualTo(helped)); }
            }
            TestContext.WriteLine(string.Join(" ", uses));
            Assert.That(uses, Is.EqualTo(new[] { "0lord", "3lord2", "6lord" }));
        }

        // X9: the Shaman gets what its help alone adds, the Warlord the rest, and together it is what was really added.
        [Test]
        public void AShamanAndAWarlordShareTheExtraDamageOfOneHit()
        {
            var encounter = Small(new[] { ("a", Warrior, 10, 2), ("crusher", Crusher, 9, 2), ("lord", Warlord, 16, 2), ("shaman", Shaman, 13, 2) }, out var motion);
            int none = Damage(Crusher, Warrior, 0), one = Damage(Crusher, Warrior, 25), both = Damage(Crusher, Warrior, 50);
            Assert.That(both, Is.GreaterThan(none));
            int together = 0;
            for (int round = 0; round < 6; round++)
                foreach (var blow in Endless(encounter, motion).Where(hit => hit.Source == "crusher"))
                {
                    Assert.That(blow.Helps.Sum(help => help.Extra), Is.EqualTo(blow.Before - blow.After - none), "round " + round);
                    if (blow.Helps.Length != 2) continue;
                    together++;
                    Assert.That(blow.Helps, Is.EqualTo(new[] { ("shaman", one - none), ("lord", both - one) }));
                }
            Assert.That(together, Is.Positive);
        }

        [Test]
        public void DreadPresenceWeakensAllVisitorsOfTheRoomAndThenWaits()
        {
            int level = FearLevel(Bulwark), plain = Feared(Bulwark, level, 0), less = Feared(Bulwark, level, -25);
            var encounter = Small(new[] { ("a", Warrior, 10, 2), ("b", Warrior, 8, 2), ("far", Warrior, 2, 1), ("lord", WightLord, 16, 2), ("wall", Bulwark, 9, 2) },
                out var motion, Visitors(level));
            var uses = new List<int>(); int weak = 0;
            for (int round = 0; round < 9; round++)
            {
                var hits = Endless(encounter, motion);
                bool afraid = round % 4 == 1 || round % 4 == 2;
                foreach (var hit in hits)
                {
                    if (hit.Source == "lord")
                    {
                        Assert.That((hit.Ability.Id, hit.Target, hit.Action), Is.EqualTo((Dread, "lord", (TypedAttack)null)));
                        uses.Add(round); afraid = true;
                        CollectionAssert.AreEquivalent(new[] { "a", "b", "far" }, encounter.Afraid(), "Also the one who reaches nobody.");
                        CollectionAssert.IsEmpty(encounter.Helped());
                    }
                    else if (hit.Target == "wall")
                    {
                        Assert.That((hit.Before - hit.After, hit.Fear), Is.EqualTo(afraid ? (less, ("lord", plain - less)) : (plain, default((string, int)))), "round " + round);
                        if (afraid) weak++;
                    }
                }
            }
            Assert.That(uses, Is.EqualTo(new[] { 0, 4, 8 })); Assert.That(weak, Is.GreaterThanOrEqualTo(8));
        }

        // One visitor who would hit weaker is not enough, and neither are two whose blows are too weak to become weaker.
        [Test]
        public void DreadPresenceIsNotWasted()
        {
            int level = FearLevel(Bulwark);
            var alone = new[] { ("a", Warrior, 10, 2), ("far", Warrior, 2, 1), ("lord", WightLord, 11, 2), ("wall", Bulwark, 9, 2) };
            var encounter = Small(alone, out var motion, Visitors(level));
            for (int round = 0; round < 3; round++) Assert.That(Endless(encounter, motion).Single(hit => hit.Source == "lord").Target, Is.EqualTo("a"));
            Assert.That(encounter.MayHelp("lord"), Is.True); CollectionAssert.IsEmpty(encounter.Afraid());
            if (level == 1) return;
            encounter = Small(new[] { ("a", Warrior, 10, 2), ("b", Warrior, 8, 2), ("lord", WightLord, 16, 2), ("wall", Bulwark, 9, 2) }, out motion, Visitors(level - 1));
            for (int round = 0; round < 3; round++) Assert.That(Endless(encounter, motion).Any(hit => hit.Source == "lord"), Is.False);
        }

        // What a boss has begun stays when it falls. Its own waiting ends.
        [Test]
        public void TheAbilityOfABossThatFallsStaysToItsEnd()
        {
            var encounter = Small(new[] { ("a", Warrior, 10, 2), ("lord", Warlord, 11, 2), ("rager", Crusher, 9, 2) }, out var motion, Visitors(5));
            Wound(motion, "a", Progression.Combat.Resolve(Warrior, 5).MaxHealth);
            Assert.That(Endless(encounter, motion).Any(hit => hit.Ability?.Id == Order), Is.True);
            Assert.That(Lasting(encounter), Is.EqualTo("rager<lord:2 lord:4"));
            Wound(motion, "lord", 1);
            Assert.That(Round(encounter).Single(hit => hit.Target == "lord").After, Is.Zero);
            Assert.That(Lasting(encounter), Is.EqualTo("rager<lord:2"));
            Assert.That(Endless(encounter, motion).Single(hit => hit.Source == "rager").Helper, Is.EqualTo("lord"));
            Assert.That(Lasting(encounter), Is.Empty);
        }

        // ---- Shared fights ----

        // A Hobgoblin and another Goblinoid on the same visitor, in whatever order and round. Exactly once in the whole fight.
        [TestCase(Hobgoblin, Goblin, 9, true)] [TestCase(Hobgoblin, Crusher, 9, true)] [TestCase(Monster + "hobgoblin_tactician", Hobgoblin, 9, true)]
        [TestCase(Warlord, Goblin, 9, true)] [TestCase(Hobgoblin, Monster + "goblin_archer", 5, true)]
        [TestCase(Hobgoblin, Skeleton, 9, false)] [TestCase(Goblin, Crusher, 9, false)] [TestCase(Hobgoblin, Goblin, 5, false)]
        public void AFightCountsOnceWhenAHobgoblinAndAnotherGoblinoidAttackTheSameVisitor(string one, string two, int x, bool counts)
        {
            var encounter = Small(new[] { ("a", Warrior, 10, 2), ("one", one, 11, 2), ("two", two, x, 2) }, out var motion); // Real visitors: harmless ones would give up.
            var shared = Enumerable.Range(0, 5).SelectMany(_ => Endless(encounter, motion)).Where(hit => hit.Shares != null).ToArray();
            Assert.That(shared.Length, Is.EqualTo(counts ? 1 : 0));
            if (counts) Assert.That(new[] { one, two }[shared[0].Shares == "one" ? 0 : 1], Does.Contain("hobgoblin"), "It counts for the Hobgoblin.");
            var (first, counted) = Shared(encounter);
            Assert.That(counted, Is.EqualTo(counts)); Assert.That(first.Length, Is.EqualTo(counts ? 0 : 1));
        }

        // Each on a visitor of its own is no shared fight, and the names of those who fall go.
        [Test]
        public void EveryVisitorHasAFirstAttackerUntilOneOfThemFalls()
        {
            var actors = new[] { ("a", Warrior, 10, 2), ("b", Warrior, 3, 2), ("one", Hobgoblin, 11, 2), ("two", Goblin, 2, 2) };
            var encounter = Small(actors, out var motion);
            for (int round = 0; round < 3; round++) Assert.That(Endless(encounter, motion).Any(hit => hit.Shares != null), Is.False);
            Assert.That(Shared(encounter).First, Is.EqualTo(new[] { "a<one", "b<two" }));
            Wound(motion, "a", 1);
            Assert.That(Round(encounter).Single(hit => hit.Target == "a").After, Is.Zero);
            Assert.That(Shared(encounter).First, Is.EqualTo(new[] { "b<two" }));
        }

        // Somebody falls in a trap between two rounds: the fear and the first attacker go at once, so that the save is right.
        [Test]
        public void WhoFallsInATrapLosesTheFearAndTheFirstAttackerAtOnce()
        {
            int level = FearLevel(Bulwark);
            var actors = new[] { ("a", Warrior, 10, 2), ("b", Warrior, 8, 2), ("gob", Monster + "goblin_archer", 13, 4), ("lord", WightLord, 16, 2), ("wall", Bulwark, 9, 2) };
            var encounter = Small(actors, out var motion, Visitors(level));
            Endless(encounter, motion);
            CollectionAssert.AreEquivalent(new[] { "a", "b" }, encounter.Afraid());
            string caught = Shared(encounter).First.Single().Split('<')[0], other = caught == "a" ? "b" : "a";
            var bodies = Bodies(motion, actors);
            motion.ApplyDamage(caught, motion.Health(caught));
            byte[] before = encounter.CaptureConfirmedRoot(); var copy = motion;
            Assert.Throws<InvalidDataException>(() => Reopen(before, ref copy, bodies, actors, Visitors(level)), "A fallen visitor is not afraid.");
            encounter.EndWhatIsOver();
            Assert.That(encounter.Afraid(), Is.EqualTo(new[] { other })); Assert.That(Shared(encounter).First, Is.Empty);
            copy = motion;
            Assert.DoesNotThrow(() => Reopen(encounter.CaptureConfirmedRoot(), ref copy, bodies, actors, Visitors(level)));
            encounter.OpenDueRound(encounter.NextRoundAt.Value);
            Assert.Throws<InvalidOperationException>(() => encounter.EndWhatIsOver(), "Never inside a round.");
        }

        // X7: the fight ends when everybody that the party has seen is defeated. Who was hidden starts the next one, and that counts anew.
        [Test]
        public void AFightThatIsOverLeavesNoMark()
        {
            var actors = new[] { ("a", Warrior, 10, 2), ("one", Hobgoblin, 11, 2), ("two", Goblin, 9, 2) };
            var encounter = Small(actors, out var motion);
            Endless(encounter, motion);
            Assert.That(Shared(encounter).Counted, Is.True);
            Wound(motion, "one", 1); Wound(motion, "two", 1);
            for (int round = 0; round < 4 && encounter.Status == FineCombatStatus.Active; round++) { Round(encounter); Wound(motion, "a", HealthOf(Warrior)); }
            Assert.That(encounter.Status, Is.EqualTo(FineCombatStatus.DefendersDefeated));
            var (first, counted) = Shared(encounter);
            Assert.That((first.Length, counted), Is.EqualTo((0, false)));
        }

        // Both bosses, a Shaman, a fight that counts, and visitors who are afraid: closed and opened after every round, or never.
        [Test]
        public void AFightWithBothBossesIsTheSameAfterEveryReopening()
        {
            int level = FearLevel(Bulwark);
            var actors = new[] { ("a", Warrior, 10, 2), ("b", Warrior, 8, 2), ("bow", Monster + "goblin_archer", 13, 4), ("c", Warrior, 4, 2), ("lord", WightLord, 16, 2), ("shaman", Shaman, 13, 1), ("wall", Bulwark, 9, 2), ("war", Warlord, 3, 2) };
            var whole = Fight(false, out var closed); var parts = Fight(true, out var reopened);
            TestContext.WriteLine(string.Join("\n", whole));
            CollectionAssert.AreEqual(whole, parts); CollectionAssert.AreEqual(closed, reopened);
            string all = string.Join(" ", whole);
            Assert.That(all, Does.Contain("<war:").And.Contain("<lord:").And.Contain("True"));

            List<string> Fight(bool reopen, out byte[] end)
            {
                var told = new List<string>();
                var encounter = Small(actors, out var motion, Visitors(level));
                end = null;
                for (int round = 0; round < 12 && encounter.Status == FineCombatStatus.Active; round++)
                {
                    // Whoever still stands is healthy again, so that the fight is long enough for everything.
                    foreach (var actor in actors.Where(item => motion.Health(item.Item1) > 0)) Wound(motion, actor.Item1, HealthOf(actor.Item2));
                    var bodies = Bodies(motion, actors);
                    told.Add(Tell(Round(encounter)) + " | " + Lasting(encounter) + " | " + string.Join(" ", Shared(encounter).First) + " " + Shared(encounter).Counted);
                    end = encounter.CaptureConfirmedRoot();
                    if (reopen && encounter.Status == FineCombatStatus.Active) encounter = Reopen(end, ref motion, bodies, actors, Visitors(level));
                }
                return told;
            }
        }

        [Test]
        public void ADamagedFearOrFirstAttackerIsRefused()
        {
            int level = FearLevel(Bulwark);
            var actors = new[] { ("a", Warrior, 10, 2), ("b", Warrior, 8, 2), ("c", "adventurer.class.mage", 11, 2), ("gob", Goblin, 11, 3), ("hob", Hobgoblin, 16, 1), ("lord", WightLord, 16, 2), ("wall", Bulwark, 9, 2) };
            var encounter = Small(actors, out var motion, Visitors(level));
            Endless(encounter, motion);
            var bodies = Bodies(motion, actors);
            motion.ApplyDamage("c", motion.Health("c"));
            (string, string, string, int)[] none = Array.Empty<(string, string, string, int)>(), fear = { ("a", Dread, "lord", 2), ("b", Dread, "lord", 2) };
            (string, string)[] nobody = Array.Empty<(string, string)>();
            foreach (var (effects, first, counted) in new[] { (fear, nobody, false), (none, new[] { ("a", "gob"), ("b", "hob") }, false), (none, nobody, true), (fear, new[] { ("b", "gob") }, false) })
                Assert.DoesNotThrow(() => Try(effects, first, counted));
            foreach (var (what, effects, first, counted) in new[] {
                ("fear on a monster", new[] { ("gob", Dread, "lord", 2) }, nobody, false), ("fear from somebody else", new[] { ("a", Dread, "wall", 2) }, nobody, false),
                ("fear that lasts too long", new[] { ("a", Dread, "lord", 3) }, nobody, false), ("fear that is over", new[] { ("a", Dread, "lord", 0) }, nobody, false),
                ("fear on somebody who fell", new[] { ("c", Dread, "lord", 2) }, nobody, false), ("fear on nobody", new[] { ("nobody", Dread, "lord", 2) }, nobody, false),
                ("fear in a wrong order", fear.Reverse().ToArray(), nobody, false), ("an unknown visitor", none, new[] { ("nobody", "gob") }, false),
                ("an unknown attacker", none, new[] { ("a", "nobody") }, false), ("a visitor who fell", none, new[] { ("c", "gob") }, false),
                ("a monster as the visitor", none, new[] { ("gob", "hob") }, false), ("an attacker without a group", none, new[] { ("a", "wall") }, false),
                ("a visitor as the attacker", none, new[] { ("a", "b") }, false), ("a wrong order", none, new[] { ("b", "gob"), ("a", "gob") }, false),
                ("a visitor twice", none, new[] { ("a", "gob"), ("a", "hob") }, false), ("names although it is counted", none, new[] { ("a", "gob") }, true) })
                Assert.Throws<InvalidDataException>(() => Try(effects, first, counted), what);

            // Nobody here shares fights, so it cannot have counted. And before the first round nothing of this can be there.
            foreach (bool begun in new[] { true, false })
            {
                var few = new[] { ("a", Warrior, 10, 2), ("gob", Goblin, 11, 2), ("other", begun ? Goblin : Hobgoblin, 9, 2) };
                var small = Small(few, out var ground); var there = Bodies(ground, few);
                if (begun) Endless(small, ground); else Assert.That(small.Begin(), Is.True);
                byte[] saved = small.CaptureConfirmedRoot(); saved[saved.Length - 1] = 1;
                var copy = ground;
                Assert.Throws<InvalidDataException>(() => Reopen(saved, ref copy, there, few));
            }

            void Try((string, string, string, int)[] effects, (string, string)[] first, bool counted)
            {
                var copy = motion; byte[] saved = encounter.CaptureConfirmedRoot();
                Reopen(saved.Take(saved.Length - Tail(encounter).Length).Concat(RunCheckpointCodec.Bytes(writer =>
                {
                    writer.Write(effects.Length);
                    foreach (var (friend, id, source, last) in effects) { writer.Write(friend); writer.Write(id); writer.Write(source); writer.Write(last); }
                    writer.Write(0);
                    writer.Write(first.Length);
                    foreach (var (visitor, monster) in first) { writer.Write(visitor); writer.Write(monster); }
                    writer.Write(counted);
                })).ToArray(), ref copy, bodies, actors, Visitors(level));
            }
        }
    }
}
#endif
