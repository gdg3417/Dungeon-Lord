#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Who comes, and what is told of the dungeon (Monsterology, step 3).
    public class VisitorRulesTests
    {
        const string First = "floor.1", Second = "floor.2", Goblin = MvpDungeonPlacementIds.GoblinOptionId,
            Archer = "combat.profile.monster.goblin_archer", Crossbowman = "combat.profile.monster.crossbowman",
            Spikes = MvpDungeonPlacementIds.SpikeTrapOptionId, Cache = "placement.option.loot_node.hidden_cache";

        static readonly MonsterProgressionRules Rules = MonsterProgressionRules.Load();
        static readonly VisitorRules Visitors = Rules.Visitors;

        // ---- The numbers of the approved workbook v0.1 ----

        [Test]
        public void TheWeightsAreThoseOfTheWorkbook()
        {
            FloorTalk Floor(int danger, double sure, int reward, double rewardSure) => new FloorTalk(danger, sure, reward, rewardSure);
            Assert.That(Enumerable.Range(1, 20).Sum(level => Visitors.Weight(level, default, 0, 0, 1)), Is.EqualTo(3.12272).Within(1e-5));
            Assert.That(Visitors.Weight(16, Floor(20, 1, 20, 1), 12, .05, .5 / 3), Is.EqualTo(.00150344).Within(1e-8));
            Assert.That(Visitors.Weight(19, Floor(20, 1, 20, 1), 12, .05, .5 / 3), Is.EqualTo(.00377835).Within(1e-8));
            Assert.That(Visitors.Weight(17, Floor(20, 1, 15, 1), 20, .9, .5), Is.EqualTo(.0109488).Within(1e-7));

            var fresh = Visitors.Shares(new[] { default(FloorTalk) }, 0);
            Assert.That(fresh.Sum(), Is.EqualTo(1).Within(1e-12));
            Assert.That(fresh[0] * .2, Is.EqualTo(.0640468).Within(1e-7)); Assert.That(fresh[1] * .2, Is.EqualTo(.0550634).Within(1e-7));
            Assert.That(fresh.Take(3).Sum(), Is.EqualTo(.831732).Within(1e-6));
            Assert.That(fresh.Select((share, i) => share * (i + 1)).Sum(), Is.EqualTo(2.39992).Within(1e-5));
            Assert.That(Visitors.Expected(fresh), Is.EqualTo((1, 3)));
            // Reach .9 and .45.
            var dangerous = Visitors.Shares(new[] { Floor(20, 1, 15, 1) }, 90);
            Assert.That(dangerous[16] * .5, Is.EqualTo(.047709).Within(1e-6)); Assert.That(dangerous[19] * .5, Is.EqualTo(.222104).Within(1e-6));
            Assert.That(Visitors.Weight(3, Floor(12, .55, 0, 0), 6.6, .45, .5), Is.EqualTo(.0784223).Within(1e-7));
            Assert.That(Visitors.Weight(12, Floor(12, .55, 0, 0), 6.6, .45, .5), Is.EqualTo(.0309229).Within(1e-7));

            var companions = Visitors.CompanionShares(8, true, .5);
            CollectionAssert.AreEqual(new[] { 7, 8, 9, 10 }, Enumerable.Range(1, 20).Where(level => companions[level - 1] > 0));
            foreach (var (level, share) in new[] { (7, .251891), (8, .44169), (9, .193489), (10, .112931) })
                Assert.That(companions[level - 1], Is.EqualTo(share).Within(1e-6));
        }

        // The first floor for 20 percent, the second for the rest, and the danger of the way there.
        [Test]
        public void TwoOpenFloorsAreWeighedTogether()
        {
            var floors = new[] { new FloorTalk(12, 1, 0, 0), new FloorTalk(4, 1, 10, 1) };
            var shares = Visitors.Shares(floors, 10);
            var weights = Enumerable.Range(1, 20).Select(level => Visitors.Weight(level, floors[0], 0, .5, .2) + Visitors.Weight(level, floors[1], 12, .5, .8)).ToArray();
            for (int i = 0; i < 20; i++) Assert.That(shares[i], Is.EqualTo(weights[i] / weights.Sum()).Within(1e-12));
            Assert.That(shares.Take(7).Sum(), Is.Zero, "Nobody of these levels dares to go through the first floor.");
        }

        // Level and goal belong together (DL-GAME-037): 20 percent for the first floor, 50 for the targets, all equally, and 30 for the deepest.
        [Test]
        public void TheGoalFitsTheLevel()
        {
            CollectionAssert.AreEqual(new[] { (VisitorGoal.FirstFloor, 0, .2), (VisitorGoal.DeepestFloor, 0, .3) }, Visitors.Goals(1), "One floor has no target.");
            CollectionAssert.AreEqual(new[] { (VisitorGoal.FirstFloor, 0, .2), (VisitorGoal.TargetFloor, 1, .5), (VisitorGoal.DeepestFloor, 1, .3) }, Visitors.Goals(2));
            CollectionAssert.AreEqual(new[] { (VisitorGoal.FirstFloor, 0, .2), (VisitorGoal.TargetFloor, 1, .125), (VisitorGoal.TargetFloor, 2, .125),
                (VisitorGoal.TargetFloor, 3, .125), (VisitorGoal.TargetFloor, 4, .125), (VisitorGoal.DeepestFloor, 4, .3) }, Visitors.Goals(5));
            var one = new[] { new FloorTalk(4, .75, 6, 1) };
            var two = new[] { new FloorTalk(2, 1, 4, 1), new FloorTalk(15, 1, 10, 1) };
            var five = Enumerable.Range(1, 5).Select(i => new FloorTalk(i * 3, 1, 4, 1)).ToArray();
            foreach (var floors in new[] { one, two, five })
            {
                var goals = Visitors.Goals(floors.Length); var levels = Visitors.Shares(floors, 50);
                Assert.That(levels.Sum(), Is.EqualTo(1).Within(1e-12));
                double Of((VisitorGoal Goal, int Floor, double Prior) goal, int level) => Visitors.Weight(level, floors[goal.Floor],
                    floors.Take(goal.Floor).Select(item => item.Danger * item.DangerCertainty).DefaultIfEmpty(0).Max(), Visitors.Reach(50), goal.Prior);
                double all = goals.Sum(goal => Enumerable.Range(1, 20).Sum(level => Of(goal, level)));
                for (int level = 1; level <= 20; level++)
                {
                    if (levels[level - 1] == 0) continue;
                    var shares = Visitors.GoalShares(level, floors, 50);
                    Assert.That(shares.Sum(), Is.EqualTo(1).Within(1e-12));
                    for (int i = 0; i < goals.Count; i++)
                        Assert.That(shares[i] * levels[level - 1], Is.EqualTo(Of(goals[i], level) / all).Within(1e-12), $"{floors.Length} floors, level {level}, goal {i}");
                }
            }
            // A weak first floor and a strong second one: the strong come for the second, the weak for the first.
            Assert.That(Visitors.GoalShares(3, two, 50)[0], Is.EqualTo(1).Within(1e-12)); Assert.That(Visitors.GoalShares(15, two, 50)[0], Is.LessThan(.15));
            int deep = 0, strong = 0;
            for (int run = 1; run <= 4000; run++)
            {
                var (levels, _, goal, floor) = Visitors.Choose("origin/run-" + run, 1, two, 50);
                Assert.That(floor, Is.EqualTo(goal == VisitorGoal.FirstFloor ? 0 : 1));
                if (levels[0] < 10) { if (levels[0] <= 10) Assert.That(goal, Is.EqualTo(VisitorGoal.FirstFloor), "level " + levels[0]); continue; }
                strong++; if (floor == 1) deep++;
            }
            double expected = Enumerable.Range(10, 11).Sum(level => Visitors.Shares(two, 50)[level - 1] * (1 - Visitors.GoalShares(level, two, 50)[0])) /
                Enumerable.Range(10, 11).Sum(level => Visitors.Shares(two, 50)[level - 1]);
            Assert.That(deep / (double)strong, Is.EqualTo(expected).Within(.05));
        }

        // The danger of the next floor counts against the level of the party: nothing up to its own level, everything from five above.
        [Test]
        public void APartyComparesTheNextFloorWithItsOwnLevel()
        {
            var config = PhaseSixA4Tests.Config();
            var six = config.PhaseSix;
            FloorTransitionPerception See(FloorTalk heard, double level = 6) => FloorTransitionPerceptionResolver.Resolve(heard, level, Visitors.Values.RiskTolerance, 1, six);
            foreach (var (danger, share) in new[] { (1, 0d), (6, 0d), (7, .2), (8, .4), (9, .6), (10, .8), (11, 1d), (12, 1d), (20, 1d) })
                foreach (double sure in new[] { .375, .75, 1 })
                {
                    var seen = See(new FloorTalk(danger, sure, 6, 1));
                    Assert.That(seen.DangerShare, Is.EqualTo(share).Within(1e-12), "How sure it is does not change the danger.");
                    Assert.That((seen.DangerKnown, seen.RewardKnown, seen.RewardScore), Is.EqualTo((true, true, 6d)));
                    Assert.That(seen.Uncertainty, Is.EqualTo((1 - sure) / 2).Within(1e-12));
                }
            Assert.That(See(new FloorTalk(8, 1, 6, 1), 6.5).DangerShare, Is.EqualTo(.3).Within(1e-12), "The average of the living.");
            var unknown = See(default);
            Assert.That((unknown.DangerKnown, unknown.RewardKnown, unknown.Uncertainty), Is.EqualTo((false, false, six.UnknownInformationUncertainty)));
            var loot = See(new FloorTalk(0, 0, 6, 1));
            Assert.That((loot.DangerKnown, loot.RewardKnown, loot.Uncertainty), Is.EqualTo((false, true, six.UnknownInformationUncertainty / 2)));

            // The table of the design: how many healthy parties with a wish for floor 2 go down.
            var share_ = new List<double>();
            foreach (var heard in new[] { default, new FloorTalk(6, 1, 6, 1), new FloorTalk(9, 1, 6, 1), new FloorTalk(10, 1, 6, 1), new FloorTalk(11, 1, 6, 1) })
            {
                int down = 0;
                for (int run = 1; run <= 1000; run++)
                {
                    var party = RunPartyGenerator.Create(config.PhaseFiveB, "run-" + run);
                    var seen = FloorTransitionPerceptionResolver.Resolve(heard, 6, Visitors.Values.RiskTolerance, party.IntelligenceInterpretationFactor, six);
                    var wish = TransientDepthObjective.Of(VisitorGoal.TargetFloor, 1, six, Visitors.Values.RuleSourceId);
                    if (FloorTransitionDecision.Resolve(six, party, First, Second, 4, wish.Pull(0, true, 1), seen).Descend) down++;
                }
                share_.Add(down / 1000d);
            }
            TestContext.WriteLine("GO DOWN unknown, equal, 3, 4, 5 above: " + string.Join(" ", share_));
            Assert.That(share_.Skip(1), Is.Ordered.Descending); Assert.That(share_.Last(), Is.GreaterThan(0), "No floor becomes unreachable through its reports alone.");
        }

        // Which wish pulls how strongly, and where to.
        [Test]
        public void TheWishPullsAsInPhaseSix()
        {
            var six = PhaseSixA4Tests.Config().PhaseSix;
            double Pull(VisitorGoal goal, int floor, int from, int open) => TransientDepthObjective.Of(goal, floor, six, "rule").Pull(from, from + 1 < open, open - 1);
            Assert.That(Pull(VisitorGoal.FirstFloor, 0, 0, 2), Is.Zero);
            Assert.That((Pull(VisitorGoal.TargetFloor, 1, 0, 2), Pull(VisitorGoal.TargetFloor, 1, 1, 5), Pull(VisitorGoal.TargetFloor, 3, 1, 5)), Is.EqualTo((.75, 0d, .75)));
            Assert.That((Pull(VisitorGoal.DeepestFloor, 1, 0, 2), Pull(VisitorGoal.DeepestFloor, 1, 1, 2)), Is.EqualTo((.5, 0d)));
        }

        [Test]
        public void SomebodyAlwaysComes()
        {
            var sure = new[] { 0, .375, .4375, .5, .55, .75, .875, 1 };
            foreach (int first in Enumerable.Range(0, 21)) foreach (double firstSure in sure) foreach (int second in new[] { 0, 1, 10, 20 })
                foreach (double secondSure in sure) foreach (int reward in new[] { 0, 20 }) foreach (int reports in new[] { 0, 1000 })
                    Assert.That(Visitors.Shares(new[] { new FloorTalk(first, firstSure, reward, 1), new FloorTalk(second, secondSure, 0, 1) }, reports).Sum(), Is.EqualTo(1).Within(1e-9));
        }

        // The same visit always gives the same party, every party stays inside its span, and a save can check that.
        [Test]
        public void APartyIsFixedByItsVisitAndStaysTogether()
        {
            var unknown = new[] { default(FloorTalk) };
            var famous = new[] { new FloorTalk(20, 1, 20, 1) };
            int elites = 0, unknownElites = 0; var seen = new HashSet<int>();
            for (int run = 1; run <= 4000; run++)
            {
                string id = "origin/run-" + run; int members = 1 + run % 5;
                var (levels, elite, goal, floor) = Visitors.Choose(id, members, famous, 1000);
                var again = Visitors.Choose(id, members, famous, 1000);
                CollectionAssert.AreEqual(levels, again.Levels); CollectionAssert.AreEqual(elite, again.Elite); Assert.That((again.Goal, again.Floor), Is.EqualTo((goal, floor)));
                Assert.That(Visitors.MayBeTogether(levels), Is.True, string.Join(",", levels));
                Assert.That(elite.Count(value => value), Is.LessThanOrEqualTo(1));
                elites += elite.Count(value => value); seen.UnionWith(levels);
                var (few, star, _, _) = Visitors.Choose(id, members, unknown, 0);
                Assert.That(Visitors.MayBeTogether(few), Is.True, string.Join(",", few)); unknownElites += star.Count(value => value);
            }
            Assert.That(seen.Max(), Is.EqualTo(20));
            Assert.That(elites, Is.InRange(320, 480), "About 10 percent."); Assert.That(unknownElites, Is.InRange(15, 70), "About 1 percent.");
        }

        [Test]
        public void TheSpanHoldsForEveryLevel()
        {
            for (int level = 1; level <= 20; level++)
            {
                int spread = new[] { 2, 3, 4, 4 }[(level - 1) / 5];
                foreach (bool upward in new[] { false, true })
                {
                    var (low, high) = Visitors.Window(level, upward);
                    Assert.That(low, Is.InRange(1, level)); Assert.That(high, Is.InRange(level, 20)); Assert.That(high - low, Is.LessThanOrEqualTo(spread));
                    if (low > 1 && high < 20) Assert.That(high - low, Is.EqualTo(spread));
                    Assert.That(Visitors.MayBeTogether(new[] { level, low, high }), Is.True);
                }
            }
            Assert.That(Visitors.MayBeTogether(new[] { 1, 4 }), Is.False); Assert.That(Visitors.MayBeTogether(new[] { 18, 13 }), Is.False);
            Assert.That(Visitors.MayBeTogether(new[] { 0 }), Is.False); Assert.That(Visitors.MayBeTogether(new[] { 21 }), Is.False);
        }

        // More health and more power, nothing else.
        [Test]
        public void AnEliteHasAQuarterMoreHealthAndPower()
        {
            var combat = Rules.Combat;
            foreach (string id in new[] { "warrior", "cleric", "rogue", "ranger", "mage" }.Select(name => "adventurer.class." + name))
                for (int level = 1; level <= 20; level++)
                {
                    var plain = combat.Resolve(id, level); var elite = combat.Resolve(id, level, elite: Visitors.Elite);
                    int More(int value) => (int)Math.Round(value * 1.25m, MidpointRounding.AwayFromZero);
                    Assert.That((elite.MaxHealth, elite.Attack), Is.EqualTo((More(plain.MaxHealth), More(plain.Attack))));
                    var target = combat.Resolve(Goblin, 1);
                    Assert.That(combat.ResolveSpatialAttack(target, id, elite, 1000, 100).Damage, Is.EqualTo(combat.ResolveSpatialAttack(target, id, plain, 1000, 100).Damage), "Its defense stays.");
                }
        }

        // ---- Reports ----

        static DungeonThing Monster(string id, int level, string profile = Goblin, string floor = First) => new DungeonThing(id, floor, profile, level);
        static DungeonThing Trap(string id, string floor = First) => new DungeonThing(id, floor, Spikes, 0);
        static DungeonThing Loot(string id, string floor = First) => new DungeonThing(id, floor, Cache, 0);
        static Dictionary<string, DungeonThing> Now(params DungeonThing[] things) => things.ToDictionary(thing => thing.Id, StringComparer.Ordinal);
        static DungeonReports Return(DungeonReports reports, int visit, DungeonThing[] met, Dictionary<string, DungeonThing> now, bool later = false, params string[] floors) =>
            reports.After(visit, 3, met, floors.Length == 0 ? new[] { First } : floors, now, later, Visitors);
        static DungeonReports Lose(DungeonReports reports, int visit, int level, bool later = false) =>
            reports.After(visit, level, null, new[] { First }, Now(), later, Visitors);
        static FloorTalk Talk(DungeonReports reports, Dictionary<string, DungeonThing> now, int floor = 0) =>
            reports.Describe(new[] { First, Second }, now, Rules, _ => 4)[floor];
        static (int, double) Danger(DungeonReports reports, Dictionary<string, DungeonThing> now, int floor = 0) =>
            Talk(reports, now, floor) is var talk ? (talk.Danger, Math.Round(talk.DangerCertainty, 6)) : default;

        [Test]
        public void ReportsBecomeSureChangeAndAreForgotten()
        {
            var goblin = Monster("a", 3); var now = Now(goblin, Monster("unseen", 20));
            Assert.That(Danger(DungeonReports.None, now), Is.EqualTo((0, 0d)));
            var reports = DungeonReports.None;
            foreach (var (visit, sure) in new[] { (1, .75), (2, .875), (3, 1), (4, 1) })
            {
                reports = Return(reports, visit, new[] { goblin }, now);
                Assert.That(Danger(reports, now), Is.EqualTo((3, sure)), "Only what was told, " + visit);
            }
            Assert.That(reports.Returned, Is.EqualTo(4));

            // Raised, another class, another floor, gone: half. Another place on its floor is not even known here.
            foreach (var changed in new[] { Now(Monster("a", 4)), Now(Monster("a", 3, Archer)), Now(Monster("a", 3, floor: Second)), Now() })
                Assert.That(Danger(reports, changed), Is.EqualTo((3, .5)));
            // Told as it was met, not as it is now. The first time it is told like that it counts as new again.
            var raised = Now(Monster("a", 9));
            Assert.That(Danger(Return(reports, 5, new[] { goblin }, raised), raised), Is.EqualTo((3, .5)));
            Assert.That(Danger(Return(reports, 5, new[] { Monster("a", 9) }, raised), raised), Is.EqualTo((9, .75)));
            // Sold or stored in the meantime: not told, and forgotten, but only by those who were on its floor.
            Assert.That(Return(reports, 5, new[] { goblin }, Now()).Things, Is.Empty);
            Assert.That(Return(reports, 5, Array.Empty<DungeonThing>(), Now(Monster("a", 3, floor: Second))).Things, Is.Empty);
            Assert.That(Return(reports, 5, Array.Empty<DungeonThing>(), Now(), false, Second).Things, Has.Count.EqualTo(1));
            // A party that saw nothing is known to have been there. A lost one tells nothing.
            Assert.That(Return(DungeonReports.None, 1, Array.Empty<DungeonThing>(), now).Returned, Is.EqualTo(1));
            var lost = Lose(reports, 5, 7);
            CollectionAssert.AreEqual(reports.Things, lost.Things); Assert.That((lost.Returned, lost.MissingLevel, lost.LostVisit, lost.LostLevel), Is.EqualTo((4, 0, 5, 7)));
        }

        [Test]
        public void TheRecordHasALimit()
        {
            var many = Enumerable.Range(0, Visitors.Values.MaximumThings + 5).Select(i => Monster("m" + i.ToString("000"), 1)).ToArray();
            Assert.That(Return(DungeonReports.None, 1, many, Now(many)).Things, Has.Count.EqualTo(Visitors.Values.MaximumThings));
            var famous = new DungeonReports(Array.Empty<(DungeonThing, int)>(), Visitors.Values.MaximumReports, 0, 0, 0);
            Assert.That(Return(famous, 1, Array.Empty<DungeonThing>(), Now()).Returned, Is.EqualTo(Visitors.Values.MaximumReports));
        }

        [Test]
        public void SeveralReportsBecomeOneDangerAndOneReward()
        {
            DungeonReports Told(params (DungeonThing, int)[] things) => new DungeonReports(things.OrderBy(item => item.Item1.Id, StringComparer.Ordinal), 5, 0, 0, 0);
            Dictionary<string, DungeonThing> As(DungeonReports reports, params DungeonThing[] changed)
            {
                var now = Now(reports.Things.Select(item => item.Thing).ToArray());
                foreach (var thing in changed) now[thing.Id] = thing;
                return now;
            }
            // The example of the design: 5 for certain (5.0) decides over 6 at half (3.0), and a trap adds one level.
            var example = Told((Monster("a", 5), 3), (Monster("b", 6), 3), (Trap("t"), 1));
            Assert.That(Danger(example, As(example, Monster("b", 7))), Is.EqualTo((6, 1d)));
            // 4 for certain and 8 at half: the higher level decides.
            var tie = Told((Monster("a", 4), 3), (Monster("b", 8), 3));
            Assert.That(Danger(tie, As(tie, Monster("b", 9))), Is.EqualTo((8, .5)));
            var advanced = Told((Monster("a", 5, Crossbowman), 3), (Monster("b", 6, Archer), 3));
            Assert.That(Danger(advanced, As(advanced)), Is.EqualTo((7, 1d)));
            var full = Told((Monster("a", 20, Crossbowman), 3), (Trap("t"), 3));
            Assert.That(Danger(full, As(full)), Is.EqualTo((20, 1d)));
            // Only traps: how many there are, up to 3, as sure as the surest.
            var traps = Told((Trap("t1"), 1), (Trap("t2"), 2), (Trap("t3"), 1), (Trap("t4"), 1));
            Assert.That(Danger(traps, As(traps)), Is.EqualTo((3, .875)));
            // Loot: the sum up to 20, and the certainty weighted with the value.
            var loot = Told((Loot("l1"), 1), (Loot("l2"), 3));
            Assert.That((Talk(loot, As(loot)).Reward, Talk(loot, As(loot)).RewardCertainty), Is.EqualTo((8, .875)));
            var much = Told(Enumerable.Range(0, 9).Select(i => (Loot("l" + i), 3)).ToArray());
            Assert.That(Talk(much, As(much)).Reward, Is.EqualTo(20));
            // Every floor for itself.
            var both = Told((Monster("a", 5), 3), (Monster("b", 9, floor: Second), 1));
            Assert.That((Danger(both, As(both)), Danger(both, As(both), 1)), Is.EqualTo(((5, 1d), (9, .75))));
        }

        // A lost party of level 9 sounds like level 12 at 55 percent (6.6), on the first floor only.
        [Test]
        public void AWarningTakesPartLikeOneMoreMonster()
        {
            DungeonReports Warned(int level, params (DungeonThing, int)[] things) => new DungeonReports(things, 5, level, 0, 0);
            var now = Now(Monster("a", 6), Trap("t"));
            Assert.That(Danger(Warned(9), now), Is.EqualTo((12, .55))); Assert.That(Danger(Warned(9), now, 1), Is.EqualTo((0, 0d)));
            Assert.That(Danger(Warned(9, (Monster("a", 6), 3), (Trap("t"), 3)), now), Is.EqualTo((12, .55)), "Traps add nothing to it.");
            var seven = Now(Monster("a", 7), Trap("t"));
            Assert.That(Danger(Warned(9, (Monster("a", 7), 3), (Trap("t"), 3)), seven), Is.EqualTo((8, 1d)));
            Assert.That(Danger(Warned(19), now), Is.EqualTo((20, .55)));
            // 11 for certain is as much as 20 at 55 percent: the higher level decides.
            Assert.That(Danger(Warned(20, (Monster("a", 11), 3)), Now(Monster("a", 11))), Is.EqualTo((20, .55)));
        }

        // The example of the design on one floor, and two parties inside at once that end in both orders.
        [Test]
        public void ALossBecomesKnownLaterAndTheWarningEndsAfterThat()
        {
            var none = Array.Empty<DungeonThing>(); var now = Now();
            var reports = Lose(DungeonReports.None, 1, 5);
            Assert.That(reports.MissingLevel, Is.Zero, "Nobody knows it yet.");
            reports = Return(reports, 2, none, now);
            Assert.That((reports.MissingLevel, reports.LostVisit), Is.EqualTo((5, 0)), "Party 3 comes with the warning.");
            reports = Return(reports, 3, none, now);
            Assert.That(reports.MissingLevel, Is.Zero, "Party 4 comes without it.");

            // The later one ends first: known at once. The earlier one ends first: only when the later one has ended.
            Assert.That(Lose(Return(DungeonReports.None, 2, none, now), 1, 5, later: true).MissingLevel, Is.EqualTo(5));
            reports = Lose(Lose(DungeonReports.None, 1, 5), 2, 8);
            Assert.That((reports.MissingLevel, reports.LostVisit, reports.LostLevel), Is.EqualTo((5, 2, 8)));
            reports = Lose(reports, 3, 2);
            Assert.That((reports.MissingLevel, reports.LostVisit), Is.EqualTo((8, 3)), "The highest counts, and a lost party ends no warning.");
            reports = Return(reports, 4, none, now);
            Assert.That(reports.MissingLevel, Is.EqualTo(2), "The warning from before ends, the loss of party 3 is new.");
            Assert.That(Return(reports, 5, none, now).MissingLevel, Is.Zero);
            // An earlier party ends while a later one is lost and not known: that one stays unknown.
            reports = Return(Lose(DungeonReports.None, 2, 8, later: false), 1, none, now, later: true);
            Assert.That((reports.MissingLevel, reports.LostVisit), Is.EqualTo((0, 2)));
        }

        static byte[] Bytes(DungeonReports reports) => RunCheckpointCodec.Bytes(reports.Write);
        static DungeonReports Read(byte[] bytes)
        {
            using var reader = new BinaryReader(new MemoryStream(bytes));
            return DungeonReports.Read(reader, Rules, new[] { First, Second }, visit => visit == 7);
        }

        [Test]
        public void SavedReportsAreReadBackAndImpossibleOnesRefused()
        {
            DungeonReports With((DungeonThing, int)[] things, int returned = 3, int missing = 0, int lost = 0, int lostLevel = 0) =>
                new DungeonReports(things, returned, missing, lost, lostLevel);
            var good = With(new[] { (Monster("a", 20, Crossbowman), 3), (Loot("b", Second), 1), (Trap("c"), 2) }, missing: 20, lost: 7, lostLevel: 1);
            CollectionAssert.AreEqual(Bytes(good), Bytes(Read(Bytes(good))));
            CollectionAssert.AreEqual(Bytes(DungeonReports.None), Bytes(Read(Bytes(DungeonReports.None))));
            foreach (var (what, wrong) in new[] {
                ("wrong order", With(new[] { (Trap("b"), 1), (Trap("a"), 1) })), ("twice", With(new[] { (Trap("a"), 1), (Trap("a"), 1) })),
                ("no name", With(new[] { (Trap(""), 1) })), ("unknown floor", With(new[] { (Trap("a", "floor.3"), 1) })),
                ("unknown kind", With(new[] { (Monster("a", 1, "combat.profile.monster.nobody"), 1) })), ("a trap with a level", With(new[] { (Monster("a", 1, Spikes), 1) })),
                ("a monster without a level", With(new[] { (Monster("a", 0), 1) })), ("level 21", With(new[] { (Monster("a", 21), 1) })),
                ("never told", With(new[] { (Trap("a"), 0) })), ("told too often", With(new[] { (Trap("a"), 4) })),
                ("nobody returned", With(new[] { (Trap("a"), 1) }, returned: 0)), ("too many parties", With(new (DungeonThing, int)[0], returned: 1001)),
                ("missing level", With(new (DungeonThing, int)[0], missing: 21)), ("missing level", With(new (DungeonThing, int)[0], missing: -1)),
                ("a visit that is not over", With(new (DungeonThing, int)[0], lost: 6, lostLevel: 1)), ("lost without a level", With(new (DungeonThing, int)[0], lost: 7)),
                ("a level without a visit", With(new (DungeonThing, int)[0], lostLevel: 1)),
                ("too many things", With(Enumerable.Range(0, 155).Select(i => (Trap("t" + i.ToString("000")), 1)).ToArray())) })
                Assert.Throws<InvalidDataException>(() => Read(Bytes(wrong)), what);
        }
    }
}
#endif
