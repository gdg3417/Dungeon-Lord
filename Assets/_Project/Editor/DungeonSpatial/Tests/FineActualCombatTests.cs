#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using DungeonBuilder.M0.Tests.EditMode;
using NUnit.Framework;

namespace DungeonBuilder.M0.Editor.DungeonSpatial
{
    public sealed partial class FineActualCombatTests
    {
        private const string Rogue = "adventurer.class.rogue";
        private const string Ranger = "adventurer.class.ranger";
        private const string Skeleton = "placement.option.monster.skeleton";

        [Test]
        public void ConfirmedCombatRootPreservesNextRoundAndRejectsPartiallyAppliedRound()
        {
            var rules = ActualLevelCombatRules.Load();
            var floor = Floor(false);
            var roster = new[] {
                Body("rogue", new FineCell(1, 1), rules.Resolve(Rogue, 6).MaxHealth),
                Body("defender", new FineCell(3, 1), rules.Resolve(Skeleton, 3).MaxHealth, true)
            };
            var motion = Motion(floor, roster);
            var retreat = new FineWithdrawal(floor, motion, Policy());
            var bindings = new[] { Bind("rogue", Rogue, 6), Bind("defender", Skeleton, 3) };
            var combat = Encounter(floor, motion, retreat, rules, bindings);
            combat.ObserveDefender("defender");
            Assert.That(combat.Begin(), Is.True);
            combat.OpenDueRound(combat.NextRoundAt.Value);
            combat.ApplyNextOpportunity(combat.CompletedRounds, combat.NextOpportunityIndex.Value);
            Assert.Throws<InvalidOperationException>(() => combat.CaptureConfirmedRoot());
            while (combat.HasOpportunity) combat.ApplyNextOpportunity(combat.CompletedRounds, combat.NextOpportunityIndex.Value);
            combat.CloseDueRound();

            var bytes = combat.CaptureConfirmedRoot();
            var limits = new SpatialSerializedInputLimits(4096, 512, 32, 1024, 4);
            var profiles = roster.ToDictionary(body => body.Id, StringComparer.Ordinal);
            var restoredMotion = FineMotion.RestoreRoot(motion.CanonicalProjection(), limits, floor, profiles,
                Timing[0], Timing[1], Timing[4], null, 1000000, .5);
            var resumed = FineActualCombat.RestoreRoot(bytes, limits, floor, restoredMotion,
                new FineWithdrawal(floor, restoredMotion, Policy()), rules, PhaseSixA4Tests.Eligible().Configuration.CombatC0.Capture(),
                "room", bindings, checked(Timing[2] * Timing[6]), Timing[5], null, profiles);
            CollectionAssert.AreEqual(bytes, resumed.CaptureConfirmedRoot());
            long next = combat.NextRoundAt.Value;
            Assert.That(resumed.NextRoundAt, Is.EqualTo(next));
            Assert.That(combat.AdvanceNext(next, out _, out var original), Is.True);
            Assert.That(resumed.AdvanceNext(next, out _, out var recovered), Is.True);
            CollectionAssert.AreEqual(original.Select(hit => (hit.At, hit.Source, hit.Target, hit.Before, hit.After, hit.Action.Damage)),
                recovered.Select(hit => (hit.At, hit.Source, hit.Target, hit.Before, hit.After, hit.Action.Damage)));
            CollectionAssert.AreEqual(combat.CaptureConfirmedRoot(), resumed.CaptureConfirmedRoot());
            CollectionAssert.AreEqual(motion.CanonicalProjection(), restoredMotion.CanonicalProjection());
        }

        [Test]
        public void TypedActualLevelDamageUsesOneEligibleCorpseModifierBeforeRounding()
        {
            var plain = Hit(false);
            var exposed = Hit(true);
            Assert.That(plain.Action.Damage, Is.EqualTo(4));
            Assert.That(exposed.Action.Damage, Is.EqualTo(5));
            Assert.That(exposed.Before - exposed.After, Is.EqualTo(5));
            Assert.That(exposed.Action.Power, Is.EqualTo(plain.Action.Power));
            Assert.That(exposed.Action.SubtypeReduction, Is.EqualTo(plain.Action.SubtypeReduction));
            Assert.That(exposed.Action.AppliedReduction, Is.EqualTo(plain.Action.AppliedReduction - .05m));
            Assert.That(exposed.From, Is.EqualTo(new FineCell(2, 1)));
            Assert.That(exposed.To, Is.EqualTo(new FineCell(3, 1)));

            FineActualCombat.Hit Hit(bool corpse)
            {
                var rules = ActualLevelCombatRules.Load();
                var floor = Floor(false);
                var a = Body("rogue", new FineCell(1, 1), rules.Resolve(Rogue, 6).MaxHealth);
                var d = Body("defender", new FineCell(corpse ? 4 : 3, 1), rules.Resolve(Skeleton, 3).MaxHealth, true);
                var roster = corpse ? new[] { a, d,
                    new FineMotion.ActorDefinition("fallen", new FineCell(3, 1), new FineMask(new[] { new FineCell(0, 0) }), 5) }
                    : new[] { a, d };
                var motion = Motion(floor, roster);
                if (corpse)
                {
                    motion.RemoveDefeated("fallen");
                    Assert.That(motion.Start(new[] { new FineMotion.Request("defender", -1, 0) }), Has.Length.EqualTo(1));
                    Assert.That(motion.CompleteNext().Single().Id, Is.EqualTo("defender"));
                }
                var retreat = new FineWithdrawal(floor, motion, Policy());
                var encounter = Encounter(floor, motion, retreat, rules, Bind("rogue", Rogue, 6), Bind("defender", Skeleton, 3));
                Assert.That(encounter.Begin(), Is.False);
                encounter.ObserveDefender("defender");
                Assert.That(encounter.Begin(), Is.True);
                Assert.That(encounter.AdvanceNext(encounter.NextRoundAt.Value, out var arrivals, out var hits), Is.True);
                Assert.That(arrivals, Is.Empty);
                return hits.Single(hit => hit.Source == "rogue");
            }
        }

        [Test]
        public void ActualZeroDamageRoundsStartProtectedRetreatThroughTheSameMotionAuthority()
        {
            var rules = ActualLevelCombatRules.Load();
            var floor = Floor(true);
            var motion = Motion(floor, new[] {
                Body("ranger", new FineCell(6, 1), rules.Resolve(Ranger, 1).MaxHealth),
                Body("defender", new FineCell(15, 1), rules.Resolve(Skeleton, 14).MaxHealth, true)
            });
            var retreat = new FineWithdrawal(floor, motion, Policy());
            retreat.ObserveKnownConnection(new FineCell(4, 1), new FineCell(5, 1));
            var encounter = Encounter(floor, motion, retreat, rules, Bind("ranger", Ranger, 1), Bind("defender", Skeleton, 14));
            encounter.ObserveDefender("defender");
            Assert.That(encounter.Begin(), Is.True);
            for (int i = 1; i <= rules.WithdrawalRounds; i++)
            {
                long due = encounter.NextRoundAt.Value;
                Assert.That(encounter.AdvanceNext(due - 1, out _, out _), Is.False);
                Assert.That(encounter.AdvanceNext(due, out var arrivals, out var hits), Is.True);
                Assert.That(arrivals, Is.Empty);
                var hit = hits.Single();
                Assert.That(hit.At, Is.EqualTo(i * 1000000L));
                Assert.That(hit.Source, Is.EqualTo("ranger"));
                Assert.That(hit.Action.Damage, Is.Zero);
                Assert.That(hit.After, Is.EqualTo(hit.Before));
            }
            Assert.That(encounter.Status, Is.EqualTo(FineCombatStatus.ProtectedRetreat));
            Assert.That(encounter.NextRoundAt, Is.Null);
            long started = motion.Now;
            for (int slice = 0; slice < 2000; slice++)
            {
                var result = retreat.Continue(17);
                if (result == FineReturnProgress.Computing) continue;
                if (result == FineReturnProgress.ArrivedAtEntrance)
                {
                    Assert.That(motion.Now, Is.GreaterThan(started));
                    Assert.That(motion.Position("defender"), Is.EqualTo(new FineCell(15, 1)));
                    Assert.That(motion.InspectCommitted().Single(actor => actor.Adventurer).Mask.At(motion.Position("ranger"))
                        .All(cell => floor.Region(cell) == "entrance"), Is.True);
                    return;
                }
                Assert.That(result, Is.EqualTo(FineReturnProgress.Started));
                retreat.Advance();
            }
            Assert.Fail("actual combat retreat did not arrive");
        }

        [TestCase(6, false, false)]
        [TestCase(12, true, false)]
        [TestCase(12, false, true)]
        public void IndividualActionUsesItsOwnReachAndSamePairClearance(int reach, bool screened, bool canEngage)
        {
            var rules = ActualLevelCombatRules.Load();
            var floor = Floor(false);
            var motion = Motion(floor, new[] {
                Body("rogue", new FineCell(1, 1), rules.Resolve(Rogue, 6).MaxHealth),
                Body("defender", new FineCell(5, 1), rules.Resolve(Skeleton, 3).MaxHealth, true)
            });
            var retreat = new FineWithdrawal(floor, motion, Policy());
            var authored = Bind("rogue", Rogue, 6);
            var attack = new FineAttackProfile(authored.Attack.Delivery, reach, authored.Attack.SourceHeightQuarterFeet,
                authored.Attack.TargetHeightQuarterFeet);
            var obstacles = screened ? Enumerable.Range(0, 5).ToDictionary(y => new FineCell(3, y), _ => 24) : null;
            var encounter = new RunSimulationService(PhaseSixA4Tests.Eligible().Configuration)
                .OpenFineCombat(floor, motion, retreat, rules, "room", new[] {
                    new FineActualCombat.Binding(authored.Id, authored.Profile, authored.Level, authored.Height, authored.Order, attack),
                    Bind("defender", Skeleton, 3)
                }, checked(Timing[2] * Timing[6]), Timing[5], obstacles);
            encounter.ObserveDefender("defender");
            Assert.That(encounter.Begin(), Is.EqualTo(canEngage));
            if (!canEngage) return;
            Assert.That(encounter.AdvanceNext(encounter.NextRoundAt.Value, out _, out var hits), Is.True);
            Assert.That(hits.Single().From, Is.EqualTo(new FineCell(2, 1)));
            Assert.That(hits.Single().To, Is.EqualTo(new FineCell(5, 1)));
        }

        [Test]
        public void EqualTimeLethalTrapSupersedesActualCombatActions()
        {
            var rules = ActualLevelCombatRules.Load();
            var floor = Floor(false);
            var source = Body("rogue", new FineCell(1, 1), 1);
            var trap = new FineTrapTrigger("spike", "spike.bound", 0, new[] { source.Anchor }, 2, 2, 0, 0);
            var contacts = new FineTrapContacts(new[] { trap }, 1000000, .5, _ => true);
            var motion = new FineMotion(floor, new[] { source,
                Body("defender", new FineCell(3, 1), rules.Resolve(Skeleton, 3).MaxHealth, true) },
                Timing[0], Timing[1], Timing[4], contacts);
            var retreat = new FineWithdrawal(floor, motion, Policy());
            var encounter = Encounter(floor, motion, retreat, rules, Bind("rogue", Rogue, 6), Bind("defender", Skeleton, 3));
            encounter.ObserveDefender("defender");
            Assert.That(encounter.Begin(), Is.True);
            Assert.That(encounter.AdvanceNext(999999, out _, out _), Is.False);
            Assert.That(encounter.AdvanceNext(1000000, out var arrivals, out var hits), Is.True);
            Assert.That(arrivals, Is.Empty);
            Assert.That(hits, Is.Empty);
            Assert.That(motion.Now, Is.EqualTo(1000000));
            Assert.That(motion.TrapOutcomes.Single().Contact.Actor, Is.EqualTo("rogue"));
            Assert.That(motion.HasCorpse(source.Anchor), Is.True);
            Assert.That(encounter.Status, Is.EqualTo(FineCombatStatus.PartyWiped));
        }

        [Test]
        public void RoundCursorRejectsDuplicateOrSkippedOpportunitiesAndKeepsOrderedHits()
        {
            var batched = Run(false);
            var sliced = Run(true);
            Assert.That(sliced.Select(Describe), Is.EqualTo(batched.Select(Describe)));
            Assert.That(sliced, Is.Not.Empty);
            string Describe(FineActualCombat.Hit hit) =>
                $"{hit.At}/{hit.Source}/{hit.Target}/{hit.Before}/{hit.After}";

            FineActualCombat.Hit[] Run(bool slicedRound)
            {
                var rules = ActualLevelCombatRules.Load();
                var floor = Floor(false);
                var motion = Motion(floor, new[] {
                    Body("rogue", new FineCell(1, 1), rules.Resolve(Rogue, 6).MaxHealth),
                    Body("defender", new FineCell(3, 1), rules.Resolve(Skeleton, 3).MaxHealth, true)
                });
                var retreat = new FineWithdrawal(floor, motion, Policy());
                var encounter = Encounter(floor, motion, retreat, rules, Bind("rogue", Rogue, 6), Bind("defender", Skeleton, 3));
                encounter.ObserveDefender("defender");
                Assert.That(encounter.Begin(), Is.True);
                long due = encounter.NextRoundAt.Value;
                if (!slicedRound)
                {
                    Assert.That(encounter.AdvanceNext(due, out _, out var all), Is.True);
                    return all;
                }

                encounter.OpenDueRound(due);
                var received = new System.Collections.Generic.List<FineActualCombat.Hit>();
                Assert.Throws<InvalidOperationException>(() => encounter.CloseDueRound());
                Assert.Throws<InvalidOperationException>(() => encounter.ApplyNextOpportunity(0, 1));
                while (encounter.HasOpportunity)
                {
                    int index = encounter.NextOpportunityIndex.Value;
                    var hit = encounter.ApplyNextOpportunity(0, index);
                    if (hit.HasValue) received.Add(hit.Value);
                    Assert.That(encounter.CompletedRounds, Is.Zero);
                    Assert.That(motion.Now, Is.EqualTo(due));
                    Assert.Throws<InvalidOperationException>(() => encounter.ApplyNextOpportunity(0, index));
                }
                encounter.CloseDueRound();
                Assert.That(encounter.CompletedRounds, Is.EqualTo(1));
                Assert.That(encounter.NextOpportunityIndex, Is.Null);
                return received.ToArray();
            }
        }

        [Test]
        public void MotionDeadlineRemainsEligibleWithoutAnActiveRound()
        {
            var rules = ActualLevelCombatRules.Load();
            var floor = Floor(false);
            var motion = Motion(floor, new[] {
                Body("rogue", new FineCell(1, 1), rules.Resolve(Rogue, 6).MaxHealth),
                Body("defender", new FineCell(9, 1), rules.Resolve(Skeleton, 3).MaxHealth, true)
            });
            var retreat = new FineWithdrawal(floor, motion, Policy());
            var encounter = Encounter(floor, motion, retreat, rules, Bind("rogue", Rogue, 6), Bind("defender", Skeleton, 3));
            Assert.That(motion.Start(new[] { new FineMotion.Request("rogue", 1, 1) }), Has.Length.EqualTo(1));
            var due = encounter.NextDeadline.Value;
            Assert.That(encounter.NextRoundAt, Is.Null);
            Assert.That(due, Is.EqualTo(282843));
            Assert.That(encounter.AdvanceNext(due - 1, out _, out _), Is.False);
            Assert.That(encounter.AdvanceNext(due, out var arrives, out var hits), Is.True);
            Assert.That(arrives.Single().Id, Is.EqualTo("rogue"));
            Assert.That(hits, Is.Empty);
            Assert.That(encounter.NextDeadline, Is.Null);
        }

        // An arrow passes friends, as in the current game. An enemy in the way stops it, unless there is room beside or above it.
        [TestCase(false, 24, 1, true)]
        [TestCase(true, 24, 1, false)]
        [TestCase(true, 12, 1, true)]
        [TestCase(true, 24, 3, true)]
        public void AnArrowPassesFriendsAndNeedsClearancePastEnemies(bool enemy, int blockerHeight, int blockerY, bool canEngage)
        {
            var rules = ActualLevelCombatRules.Load();
            var floor = Floor(false);
            var mask = new FineMask(new[] { new FineCell(0, 0) });
            var motion = Motion(floor, new[] {
                new FineMotion.ActorDefinition("ranger", new FineCell(1, 1), mask, 5, 1),
                new FineMotion.ActorDefinition("between", new FineCell(4, blockerY), mask, 5, 1, adventurer: !enemy, station: enemy ? "room" : null),
                new FineMotion.ActorDefinition("defender", new FineCell(8, 1), mask, 5, 1, adventurer: false, station: "room")
            });
            var retreat = new FineWithdrawal(floor, motion, Policy());
            var shot = new FineAttackProfile(FineDeliveryKind.Projectile, 60, 18, 13);
            var melee = new FineAttackProfile(FineDeliveryKind.Melee, 6, 12, 12);
            var encounter = Encounter(floor, motion, retreat, rules,
                new FineActualCombat.Binding("ranger", Ranger, 1, 24, 0, shot),
                new FineActualCombat.Binding("between", enemy ? Skeleton : Rogue, enemy ? 3 : 1, blockerHeight, 0, melee),
                new FineActualCombat.Binding("defender", Skeleton, 3, 14, 0, melee));
            encounter.ObserveDefender("defender");
            Assert.That(encounter.Begin(), Is.EqualTo(canEngage));
            if (!canEngage) return;
            Assert.That(encounter.AdvanceNext(encounter.NextRoundAt.Value, out _, out var hits), Is.True);
            var attack = hits.Single();
            Assert.That(attack.From, Is.EqualTo(new FineCell(1, 1)));
            Assert.That(attack.To, Is.EqualTo(new FineCell(8, 1)));
        }

        [TestCase(Ranger)]
        [TestCase("adventurer.class.mage")]
        public void APreviouslyDiscoveredDefenderNeedsAnAuthorizedCurrentTarget(string profile)
        {
            var floor = Floor(false);
            var mask = new FineMask(new[] { new FineCell(0, 0) });
            var rules = ActualLevelCombatRules.Load();
            var seen = new FineCell(8, 1);
            var traces = new List<(long Time, int Damage)>();

            foreach (var shift in new[] { new FineCell(0, 1), new FineCell(1, 0) })
            {
                var motion = Motion(floor, new[] {
                    new FineMotion.ActorDefinition("ranger", new FineCell(1, 1), mask, 5, 1),
                    new FineMotion.ActorDefinition("defender", seen, mask, 5, 1, adventurer: false, station: "room")
                });
                var combat = Encounter(floor, motion, new FineWithdrawal(floor, motion, Policy()), rules,
                    Bind("ranger", profile, 1), Bind("defender", Skeleton, 3));
                combat.ObserveDefender("defender");
                Assert.That(combat.Begin(), Is.True);
                Assert.That(motion.Start(new[] { new FineMotion.Request("defender", shift.X, shift.Y) }), Is.Not.Empty);
                motion.CompleteTransitionsAt(motion.NextDeadline.Value);

                long first = combat.NextRoundAt.Value;
                var withheld = combat.ActAt(first, (_, target) => motion.InspectCommitted()
                    .Single(body => body.Id == target).Anchor.Equals(seen));
                Assert.That(withheld, Is.Empty);
                var newlyObserved = motion.InspectCommitted().Single(body => body.Id == "defender").Anchor;
                long second = combat.NextRoundAt.Value;
                var authorized = combat.ActAt(second, (_, target) => motion.InspectCommitted()
                    .Single(body => body.Id == target).Anchor.Equals(newlyObserved));
                Assert.That(authorized.Single().To, Is.EqualTo(newlyObserved));
                traces.Add((first, authorized.Single().Before - authorized.Single().After));
            }

            Assert.That(traces[0], Is.EqualTo(traces[1]));
        }

        private const string Monster = "combat.profile.monster.";
        private static readonly MonsterProgressionRules Progression = MonsterProgressionRules.Load();

        // Reach is written twice, as tiles in the combat rules and as quarter feet for the body. Goblins shoot from three feet. Their forms are taller.
        [Test]
        public void EveryMonsterReachesAsFarAsItsRulesSay()
        {
            foreach (string id in Progression.Combat.EnabledMonsterIds)
            {
                var stats = Progression.Combat.Resolve(id, 1);
                var bound = Bind("one", id, 1);
                Assert.That(bound.Attack.ReachQuarterFeet, Is.EqualTo(stats.Adjacent || id == WightLord ? 6 : stats.Range * 20), id); // All stronger forms strike beside them.
                Assert.That(bound.Attack.Delivery, Is.EqualTo(stats.Action == "Melee" ? FineDeliveryKind.Melee :
                    stats.Action == "Ranged" ? FineDeliveryKind.Projectile : FineDeliveryKind.Manifested), id);
                bool goblin = bound.Tactics.FocusGroup != null && Progression.FormOf(id) == null;
                Assert.That((bound.Height, bound.Attack.SourceHeightQuarterFeet), Is.EqualTo(goblin ? (14, 12) : (24, 18)), id);
            }
        }

        // Whom a monster attacks when it can reach all five: the first of its order, then the next one when that one is gone.
        [TestCase("goblin_rogue", "mage cleric ranger rogue warrior")]
        [TestCase("goblin_archer", "mage ranger cleric rogue warrior")]
        [TestCase("skeleton_archer", "mage ranger cleric rogue warrior")]
        [TestCase("goblin_spearman", "warrior rogue ranger cleric mage")]
        [TestCase("goblin_shaman", "warrior rogue ranger cleric mage")]
        [TestCase("skeleton_warrior", "warrior rogue ranger cleric mage")]
        [TestCase("zombie_ravager", "warrior rogue ranger cleric mage")]
        [TestCase("zombie_bulwark", "warrior rogue ranger cleric mage")]
        [TestCase("crossbowman", "mage ranger cleric rogue warrior")]
        [TestCase("boneguard", "warrior rogue ranger cleric mage")]
        [TestCase("hobgoblin_warlord", "warrior rogue ranger cleric mage")]
        [TestCase("wight_lord", "warrior rogue ranger cleric mage")]
        public void EveryClassChoosesItsOwnTargets(string name, string order)
        {
            var left = order.Split(' ');
            while (left.Length > 0)
            {
                var visitors = left.OrderBy(id => id, StringComparer.Ordinal).Select((id, i) => (Id: id, Profile: "adventurer.class." + id, X: 10, Y: i)).ToArray();
                // Everyone stands in reach of this test's longer arm, and nobody can strike back.
                var encounter = Small(visitors.Append(("monster", Monster + name, 2, 2)).ToArray(), actor =>
                    new FineActualCombat.Binding(actor.Id, actor.Profile, 1, actor.Height, 0, actor.Id == "monster" ?
                        new FineAttackProfile(FineDeliveryKind.Projectile, 80, 12, 12) : new FineAttackProfile(FineDeliveryKind.Melee, 6, 12, 12), actor.Tactics));
                Assert.That(Round(encounter).Single().Target, Is.EqualTo(left[0]));
                left = left.Skip(1).ToArray();
            }
        }

        // The Goblin Rogue strikes "b", the only one beside it. Another Goblin helps with "b", others take the first one as always.
        // A better class still comes first.
        [TestCase("goblin_archer", "warrior", "b")]
        [TestCase("skeleton_archer", "warrior", "a")]
        [TestCase("goblin_archer", "mage", "a")]
        public void GoblinsShareATargetOfTheSameClassWithinARound(string archer, string first, string expected)
        {
            var encounter = Small(new[] { ("a", "adventurer.class." + first, 10, 0), ("b", "adventurer.class.warrior", 10, 3),
                ("rogue", Monster + "goblin_rogue", 9, 3), ("shooter", Monster + archer, 2, 1) }, weak: "rogue");
            var hits = Round(encounter);
            Assert.That(hits.Single(hit => hit.Source == "rogue").Target, Is.EqualTo("b"));
            Assert.That(hits.Single(hit => hit.Source == "shooter").Target, Is.EqualTo(expected));
            // "b" has defeated the weak Rogue. The next round starts without a shared target.
            Assert.That(hits.Single(hit => hit.Target == "rogue").After, Is.Zero);
            Assert.That(Round(encounter).Single(hit => hit.Source == "shooter").Target, Is.EqualTo("a"));
        }

        [TestCase("goblin_archer")]
        [TestCase("skeleton_archer")]
        public void ArchersShootPastFriendsAndNotThroughWalls(string archer)
        {
            var actors = new[] { ("a", "adventurer.class.warrior", 12, 1), ("friend", Monster + "zombie_bulwark", 6, 1), ("shooter", Monster + archer, 2, 1) };
            Assert.That(Round(Small(actors)).Single().Target, Is.EqualTo("a"));
            Assert.That(Small(actors, wall: 8).Begin(), Is.False);
        }

        // ---- What outlasts a round ----

        private const string Shaman = Monster + "goblin_shaman", Bulwark = Monster + "zombie_bulwark", Support = "ability.shaman_support";
        private static readonly (string, string, int, int)[] Helpers = {
            ("a", "adventurer.class.warrior", 10, 2), ("shaman", Shaman, 10, 3), ("wall", Bulwark, 9, 2) },
            Apart = { Helpers[0], ("shaman", Shaman, 13, 2), Helpers[2] };

        // Help with its own numbers, so that these tests say what the rules do, whatever the data says.
        private static Func<FineActualCombat.Binding, FineActualCombat.Binding> Helping(int lasting, int waiting) => actor =>
            actor.Tactics?.Ability is not MonsterAbility ability ? actor : new FineActualCombat.Binding(actor.Id, actor.Profile, 1, actor.Height, 0, actor.Attack,
                new MonsterTactics(actor.Tactics.TargetClassOrder, actor.Tactics.FocusGroup, new MonsterAbility(ability.Id, lasting, waiting, 25, ability.ManaPercent)));
        private static readonly Func<FineActualCombat.Binding, FineActualCombat.Binding> Waits = Helping(1, 1);

        // One round in which the Shaman may help first. Then the fight is saved and opened again, and goes on from there.
        private static void Round(ref FineActualCombat encounter, ref FineMotion motion, bool help, string friend = "wall")
        {
            if (encounter.NextRoundAt == null) Assert.That(encounter.Begin(), Is.True);
            var bodies = Bodies(motion);
            encounter.OpenDueRound(encounter.NextRoundAt.Value);
            if (help)
            {
                encounter.Help("shaman", friend);
                Assert.That(encounter.IsHelped(friend, Support), Is.True, "At once.");
                Assert.That(encounter.MayHelp("shaman"), Is.False);
            }
            while (encounter.HasOpportunity) encounter.ApplyNextOpportunity(encounter.CompletedRounds, encounter.NextOpportunityIndex.Value);
            encounter.CloseDueRound();
            byte[] saved = encounter.CaptureConfirmedRoot();
            encounter = Reopen(saved, ref motion, bodies, change: Waits);
            CollectionAssert.AreEqual(saved, encounter.CaptureConfirmedRoot());
        }

        // Everybody, also who has fallen: a real save knows them from the party and the dungeon.
        private static Dictionary<string, FineMotion.ActorDefinition> Bodies(FineMotion motion, (string, string, int, int)[] actors = null) =>
            motion.InspectDefinitions().Concat((actors ?? Helpers).Select(actor => new FineMotion.ActorDefinition(actor.Item1, new FineCell(actor.Item3, actor.Item4),
                new FineMask(new[] { new FineCell(0, 0) }), 5, 1, adventurer: actor.Item2.StartsWith("adventurer."), station: actor.Item2.StartsWith("adventurer.") ? null : "room")))
            .GroupBy(body => body.Id).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        private static FineActualCombat Reopen(byte[] saved, ref FineMotion motion, Dictionary<string, FineMotion.ActorDefinition> bodies,
            (string, string, int, int)[] actors = null, Func<FineActualCombat.Binding, FineActualCombat.Binding> change = null)
        {
            var limits = new SpatialSerializedInputLimits(4096, 512, 32, 1024, 4);
            motion = FineMotion.RestoreRoot(motion.CanonicalProjection(), limits, Floor(false), bodies, Timing[0], Timing[1], Timing[4], null, 1000000, .5);
            return FineActualCombat.RestoreRoot(saved, limits, Floor(false), motion, new FineWithdrawal(Floor(false), motion, Policy()), Progression.Combat,
                PhaseSixA4Tests.Eligible().Configuration.CombatC0.Capture(), "room", (actors ?? Helpers).Select(actor => Bind(actor.Item1, actor.Item2, 1)).Select(change ?? (binding => binding)).ToArray(),
                checked(Timing[2] * Timing[6]), Timing[5], null, bodies);
        }

        // Help in round 0 counts through round 1. The Shaman may help again in round 2. If it does not, because help would add
        // nothing, an old waiting time must not make the save unreadable.
        [Test]
        public void HelpAndItsWaitingTimeLeaveTheSaveWhenTheyAreOver()
        {
            // The Shaman stands out of the warrior's reach, so that nobody falls in four rounds.
            var encounter = Small(Apart, out var motion, Waits);
            Assert.That(encounter.MayHelp("shaman"), Is.True); Assert.That(encounter.MayHelp("wall"), Is.False); Assert.That(encounter.MayHelp("a"), Is.False);
            Round(ref encounter, ref motion, help: true);
            Assert.That(encounter.IsHelped("wall", Support), Is.True); Assert.That(encounter.MayHelp("shaman"), Is.False, "It waits one round.");
            Assert.That(Lasting(encounter), Is.EqualTo("wall<shaman:1 shaman:2"));
            Round(ref encounter, ref motion, help: false);
            Assert.That(encounter.IsHelped("wall", Support), Is.False); Assert.That(encounter.MayHelp("shaman"), Is.True);
            Assert.That(Lasting(encounter), Is.Empty);
            Round(ref encounter, ref motion, help: false); Assert.That(Lasting(encounter), Is.Empty);
            Assert.That(encounter.MayHelp("shaman"), Is.True);
            Round(ref encounter, ref motion, help: true);
            Assert.That(Lasting(encounter), Is.EqualTo("wall<shaman:4 shaman:5"));
        }

        [Test]
        public void HelpStaysWhenOnlyItsGiverFalls()
        {
            var encounter = Small(Helpers, out var motion, Waits, weak: "shaman");
            Round(ref encounter, ref motion, help: true);
            Assert.That(motion.Health("shaman"), Is.Zero);
            Assert.That(Lasting(encounter), Is.EqualTo("wall<shaman:1"));
            Round(ref encounter, ref motion, help: false);
            Assert.That(Lasting(encounter), Is.Empty);
        }

        [Test]
        public void HelpEndsWithTheHelpedFriendAndWithTheFight()
        {
            var encounter = Small(Apart, out var motion, Waits, weak: "wall");
            Round(ref encounter, ref motion, help: true);
            Assert.That(motion.Health("wall"), Is.Zero);
            Assert.That(Lasting(encounter), Is.EqualTo("shaman:2"));

            encounter = Small(Helpers, out motion, Waits, weak: "a");
            Round(ref encounter, ref motion, help: true);
            Assert.That(encounter.Status, Is.EqualTo(FineCombatStatus.PartyWiped));
            Assert.That(Lasting(encounter), Is.Empty);
        }

        [Test]
        public void ADamagedOrImpossibleHelpIsRefused()
        {
            var encounter = Small(Helpers, out var motion, Waits, weak: "shaman");
            Round(ref encounter, ref motion, help: true);
            Refuses(new[] { ("wall", Support, "shaman", 1) }, new[] { ("shaman", 2) }, "a defeated fighter does not wait");
            // The warrior strikes the Shaman first, so the wall falls only when it stands alone in reach.
            encounter = Small(Apart, out motion, Waits, weak: "wall");
            Round(ref encounter, ref motion, help: true);
            Refuses(new[] { ("wall", Support, "shaman", 1) }, new[] { ("shaman", 2) }, "a defeated friend has no help");

            encounter = Small(Helpers, out motion, Waits);
            Assert.That(encounter.Begin(), Is.True);
            Refuses(new[] { ("wall", Support, "shaman", 0) }, null, "nobody acted yet");
            Refuses(null, new[] { ("shaman", 1) }, "nobody acted yet");
            Round(ref encounter, ref motion, help: true);
            var good = (Effects: new[] { ("wall", Support, "shaman", 1) }, Waiting: new[] { ("shaman", 2) });
            Assert.DoesNotThrow(() => Try(good.Effects, good.Waiting));
            CollectionAssert.AreEqual(encounter.CaptureConfirmedRoot(), Bytes(good.Effects, good.Waiting), "The test writes what the game writes.");
            foreach (var (what, effect) in new[] {
                ("an unknown friend", ("nobody", Support, "shaman", 1)), ("an unknown help", ("wall", "ability.none", "shaman", 1)),
                ("an unknown giver", ("wall", Support, "nobody", 1)), ("a giver who cannot help", ("shaman", Support, "wall", 1)),
                ("help for itself", ("shaman", Support, "shaman", 1)), ("help for the other side", ("a", Support, "shaman", 1)),
                ("over", ("wall", Support, "shaman", 0)), ("too long", ("wall", Support, "shaman", 2)) })
                Refuses(new[] { effect }, good.Waiting, what);
            Refuses(good.Effects.Concat(good.Effects).ToArray(), good.Waiting, "twice");
            foreach (var (what, wait) in new[] { ("an unknown fighter", ("nobody", 2)), ("one without an ability", ("wall", 2)), ("an adventurer", ("a", 2)),
                ("no longer in the future", ("shaman", 1)), ("too late", ("shaman", 3)), ("the mark for once in a fight", ("shaman", -1)) })
                Refuses(good.Effects, new[] { wait }, what);
            Refuses(good.Effects, good.Waiting.Concat(good.Waiting).ToArray(), "twice");

            void Refuses((string, string, string, int)[] effects, (string, int)[] waiting, string what) =>
                Assert.Throws<InvalidDataException>(() => Try(effects, waiting), what);
            void Try((string, string, string, int)[] effects, (string, int)[] waiting)
            {
                var copy = motion;
                Reopen(Bytes(effects, waiting), ref copy, Bodies(motion), change: Waits);
            }
            byte[] Bytes((string, string, string, int)[] effects, (string, int)[] waiting)
            {
                byte[] saved = encounter.CaptureConfirmedRoot();
                return saved.Take(saved.Length - Tail(encounter).Length).Concat(RunCheckpointCodec.Bytes(writer =>
                {
                    writer.Write(effects?.Length ?? 0);
                    foreach (var (friend, id, source, last) in effects ?? Array.Empty<(string, string, string, int)>())
                    { writer.Write(friend); writer.Write(id); writer.Write(source); writer.Write(last); }
                    writer.Write(waiting?.Length ?? 0);
                    foreach (var (id, first) in waiting ?? Array.Empty<(string, int)>()) { writer.Write(id); writer.Write(first); }
                    // Who attacked first stays as it is: that has tests of its own.
                    var (attackers, counted) = Shared(encounter);
                    writer.Write(attackers.Length);
                    foreach (string first in attackers) foreach (string name in first.Split('<')) writer.Write(name);
                    writer.Write(counted);
                })).ToArray();
            }
        }

        // The part of a saved fight behind what was observed.
        private static byte[] Tail(FineActualCombat encounter)
        {
            byte[] saved = encounter.CaptureConfirmedRoot();
            using var reader = new BinaryReader(new MemoryStream(saved));
            reader.ReadString(); reader.ReadInt32(); reader.ReadInt32(); reader.ReadInt32(); reader.ReadInt64();
            for (int left = reader.ReadInt32(); left > 0; left--) reader.ReadString();
            return saved.Skip((int)reader.BaseStream.Position).ToArray();
        }

        private static string Lasting(FineActualCombat encounter)
        {
            using var reader = new BinaryReader(new MemoryStream(Tail(encounter)));
            var found = new List<string>();
            for (int left = reader.ReadInt32(); left > 0; left--)
            {
                string friend = reader.ReadString();
                CollectionAssert.Contains(new[] { Support, Brace, Order, Dread }, reader.ReadString());
                found.Add(friend + "<" + reader.ReadString() + ":" + reader.ReadInt32());
            }
            for (int left = reader.ReadInt32(); left > 0; left--) found.Add(reader.ReadString() + ":" + reader.ReadInt32());
            return string.Join(" ", found);
        }

        private static FineActualCombat.Hit[] Round(FineActualCombat encounter)
        {
            if (encounter.NextRoundAt == null) Assert.That(encounter.Begin(), Is.True);
            return encounter.ActAt(encounter.NextRoundAt.Value);
        }

        // Bodies of one foot, so that many stand in reach without hiding each other. All values are those of the game.
        private static FineActualCombat Small((string Id, string Profile, int X, int Y)[] actors, Func<FineActualCombat.Binding, FineActualCombat.Binding> change = null,
            string weak = null, int? wall = null) => Small(actors, out _, change, weak, wall);

        private static FineActualCombat Small((string Id, string Profile, int X, int Y)[] actors, out FineMotion motion,
            Func<FineActualCombat.Binding, FineActualCombat.Binding> change = null, string weak = null, int? wall = null)
        {
            var rules = Progression.Combat;
            var floor = Floor(false);
            var mask = new FineMask(new[] { new FineCell(0, 0) });
            motion = Motion(floor, actors.Select(actor => new FineMotion.ActorDefinition(actor.Id, new FineCell(actor.X, actor.Y), mask, 5,
                actor.Id == weak ? 1 : rules.Resolve(actor.Profile, 1).MaxHealth, adventurer: !rules.IsEnabledMonster(actor.Profile),
                station: rules.IsEnabledMonster(actor.Profile) ? "room" : null)).ToArray());
            var obstacles = wall.HasValue ? Enumerable.Range(0, 5).ToDictionary(y => new FineCell(wall.Value, y), _ => 24) : null;
            var encounter = new RunSimulationService(PhaseSixA4Tests.Eligible().Configuration).OpenFineCombat(floor, motion,
                new FineWithdrawal(floor, motion, Policy()), rules, "room",
                actors.Select(actor => Bind(actor.Id, actor.Profile, 1)).Select(change ?? (binding => binding)).ToArray(),
                checked(Timing[2] * Timing[6]), Timing[5], obstacles);
            foreach (var actor in actors.Where(actor => rules.IsEnabledMonster(actor.Profile))) encounter.ObserveDefender(actor.Id);
            return encounter;
        }

        private static readonly byte[] Csv = File.ReadAllBytes(FineGeometryAuthoring.InputPath);
        private static readonly byte[] Export = File.ReadAllBytes(FineGeometryAuthoring.OutputPath);
        private static readonly FineGeometryAuthoring.Row[] Rows = FineGeometryAuthoring.ReadVerifiedRows(Csv, Export);
        private static readonly int[] Timing = Rows.Single(row => row.Kind == "Timing").Values;

        private static FineRetreatPolicy Policy() => FineGeometryAuthoring.ReadVerifiedRetreatPolicy(Csv, Export);

        private static FineActualCombat.Binding Bind(string actor, string profile, int level) =>
            new FineActualCombat.Binding(actor, profile, level, Rows.Single(row => row.Id == profile && row.Kind == "Actor").Values[3],
                0, FineGeometryAuthoring.ReadVerifiedAttack(Csv, Export, profile, "ordinary"), Progression.Tactics(profile));

        private static FineFloorGeometry Floor(bool entrance)
        {
            var tiles = Enumerable.Range(0, 4).Select(x => new System.Collections.Generic.KeyValuePair<TileCoordinate, string>(
                new TileCoordinate(x, 0), entrance && x == 0 ? "entrance" : "room"));
            return new FineFloorGeometry(tiles,
                entrance ? new[] { (new TileCoordinate(0, 0), new TileCoordinate(1, 0)) } :
                    Array.Empty<(TileCoordinate, TileCoordinate)>(),
                Array.Empty<FineCell>(), entrance ? "entrance" : null, stationRooms: new[] { "room" });
        }

        private static FineMotion.ActorDefinition Body(string id, FineCell anchor, int health, bool defender = false) =>
            new FineMotion.ActorDefinition(id, anchor, new FineMask(from y in Enumerable.Range(0, 2)
                from x in Enumerable.Range(0, 2) select new FineCell(x, y)), 5, health,
                adventurer: !defender, station: defender ? "room" : null);

        private static FineMotion Motion(FineFloorGeometry floor, FineMotion.ActorDefinition[] roster) =>
            new FineMotion(floor, roster, Timing[0], Timing[1], Timing[4]);

        private static FineActualCombat Encounter(FineFloorGeometry floor, FineMotion motion, FineWithdrawal retreat,
            ActualLevelCombatRules rules, params FineActualCombat.Binding[] bindings) =>
            new RunSimulationService(PhaseSixA4Tests.Eligible().Configuration)
                .OpenFineCombat(floor, motion, retreat, rules, "room", bindings, checked(Timing[2] * Timing[6]), Timing[5]);
    }
}
#endif
