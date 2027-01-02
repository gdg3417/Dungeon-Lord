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
    // Why a party comes, what it heard of the second floor, and whether it goes there (milestone 4, step 1).
    public partial class H1F4RecoveryIntegrationTests
    {
        static FloorTalk[] HeardBy(object party) => PartyField<FloorTalk[]>(party, "Heard");

        // Both floors with loot and one Goblin on the second one, which has this level.
        static OccupiedRootBench TwoFloors(int level, int more = 0)
        {
            var bench = OccupiedRootBench.Build();
            bench.Saves = false;
            Spend(bench, 900);
            string second = bench.Second + ".room.player.0000";
            Change(bench, BuyItems(bench, bench.First, Purchase(FirstRoom(bench), LootCategory, Cache, 16, 16)));
            if (more > 0) Change(bench, BuyItems(bench, bench.Second, Purchase(second, MonsterCategory, Goblin, 12, 12)));
            ChangeMonsters(bench, monsters => monsters.With(monsters.Records.Select(record => new MonsterContinuityRecord(record.AssignmentId, level,
                MaximumHealth(Goblin, level), false, new MonsterInvestment(record.Investment.BaseMana, 1, Enumerable.Range(1, level - 1).Select(step =>
                    bench.Inputs.Progression.ProgressionMana(step, step + 1)))))));
            bench.Save();
            return bench;
        }

        // The button of the preview: so many parties have told everything as it stands now.
        static void TellEverything(OccupiedRootBench bench, int returned)
        {
            var trial = bench.Dungeon.Copy();
            trial.Apply(FineNativeBootstrap.PlayerActionKind.PreviewReports, System.Text.Encoding.ASCII.GetBytes(returned.ToString(System.Globalization.CultureInfo.InvariantCulture)), bench.Validated);
            bench.Dungeon = trial;
            Assert.That(ReportsOf(bench).Returned, Is.EqualTo(returned));
        }

        // One visit from the arrival to the end. The floor it reached, and whether somebody came back.
        static (int Highest, int Floor, bool Back) OneVisit(OccupiedRootBench bench)
        {
            RuntimeNow(bench).structureRuntime.ManaReserve = 900;
            if (bench.Dungeon.Core.ObserveOccupiedFloors().Count == 0) Assert.That(bench.Admit(), Is.True);
            Assert.That(ReportsOf(bench).Returned, Is.LessThan(bench.Inputs.Progression.Visitors.Values.MaximumReports), "From there on a survivor is not counted.");
            int run = RunOf(OnlyParty(bench)), told = ReportsOf(bench).Returned, floor = 0, highest = RosterOf(OnlyParty(bench)).Members.Max(member => member.Level);
            for (int second = 0; Inside(bench, run); second++)
            {
                Assert.That(second, Is.LessThan(600), Situation(Party(bench, run)));
                floor = Math.Max(floor, PartyField<int>(Party(bench, run), "FloorOrdinal"));
                bench.Observe();
            }
            return (highest, floor, ReportsOf(bench).Returned > told);
        }

        // Nothing is tuned here. It fails only when nobody reaches a floor.
        [Test, Timeout(840000)]
        public void H1FineSomebodyReachesTheSecondFloorWhateverIsToldOfIt([Values("unknown", "equal", "much stronger")] string what)
        {
            var bench = TwoFloors(what == "much stronger" ? 15 : 3);
            var visits = new List<(int Highest, int Floor, bool Back)>();
            for (int visit = 0; visit < 16; visit++)
            {
                if (bench.Dungeon.Core.ObserveOccupiedFloors().Count == 0) TellEverything(bench, what == "unknown" ? 0 : 900);
                visits.Add(OneVisit(bench));
            }
            foreach (var group in visits.GroupBy(visit => (visit.Highest - 1) / 5).OrderBy(group => group.Key))
                TestContext.WriteLine($"REACHED {what}, levels {group.Key * 5 + 1}-{group.Key * 5 + 5}: only floor 1 {group.Count(visit => visit.Floor == 0)}, floor 2 {group.Count(visit => visit.Floor == 1)}, " +
                    $"lost {group.Count(visit => !visit.Back)}");
            Assert.That(visits.Count(visit => visit.Floor == 1), Is.Positive);
        }

        // Nobody returns from floor 2, so nobody tells of it. The reports change from visit to visit, as in play. This counts how many
        // visits it takes until the first survivor tells. The number is reported and nothing is tuned.
        [Test, Timeout(840000)]
        public void H1FineItIsCountedHowLongADeadlySecondFloorStaysUnknown([Values("strong", "very strong")] string what)
        {
            var bench = TwoFloors(what == "strong" ? 10 : 20, more: 1);
            const int most = 40;
            int visits = 0, down = 0, lost = 0, warned = 0; bool known = false;
            var log = new List<string>();
            while (!known && visits < most)
            {
                if (ReportsOf(bench).MissingLevel > 0) warned++;
                var (highest, floor, back) = OneVisit(bench);
                visits++; if (floor == 1) down++; if (!back) lost++;
                known = ReportsOf(bench).Things.Any(item => item.Thing.Floor == bench.Second);
                Assert.That(known, Is.EqualTo(floor == 1 && back), "Only a survivor tells of it.");
                log.Add($"{highest}{(floor == 1 ? "d" : "u")}{(back ? "" : "x")}");
                // The next party has heard nothing of the second floor, whatever happened on it.
                if (known || bench.Dungeon.Core.ObserveOccupiedFloors().Count != 0) continue;
                Assert.That(bench.Admit(), Is.True);
                Assert.That(HeardBy(OnlyParty(bench)).Single(), Is.EqualTo(default(FloorTalk)));
            }
            TestContext.WriteLine($"UNKNOWN {what}: {(known ? "told after visit " + visits : "not told within " + most + " visits")}; {down} went down, {lost} were lost, a warning stood at {warned} arrivals. " +
                "Highest level, d = went down, x = lost: " + string.Join(" ", log));
        }

        // A floor closes while a party is on it. What the party tells stays known, on the closed floor and when it opens again. What was
        // sold in the meantime is forgotten, and what changed counts half (finding F1 of review 7).
        [Test, Timeout(840000)]
        public void H1FineWhatIsToldOfAClosedFloorStaysKnown()
        {
            var bench = TwoFloors(1);
            string goblin = At(bench, bench.Second, 0, 0), trap = At(bench, bench.Second, 2, 0), loot = At(bench, bench.Second, 6, 6);
            int run = 0;
            for (int seconds = 0; run == 0 || !Inside(bench, run) || PartyField<int>(Party(bench, run), "FloorOrdinal") == 0; seconds++)
            {
                Assert.That(seconds, Is.LessThan(1200), "No party went down.");
                if (ReportsOf(bench).Things.Any(item => item.Thing.Floor == bench.Second)) TellEverything(bench, 0);
                RuntimeNow(bench).structureRuntime.ManaReserve = 900;
                if (bench.Admit()) run = RunOf(OnlyParty(bench));
                bench.Observe();
            }
            Act(bench, FineNativeBootstrap.PlayerActionKind.FloorClosing);
            Change(bench, GiveUp(bench, bench.Second, trap, MvpDungeonPlacementIds.SpikeTrapOptionId, 0));
            for (int seconds = 0; Inside(bench, run); seconds++) { Assert.That(seconds, Is.LessThan(600)); bench.Observe(); }
            string[] Known() => ReportsOf(bench).Things.Where(item => item.Thing.Floor == bench.Second).Select(item => item.Thing.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray();
            string[] told = Known();
            TestContext.WriteLine("TOLD " + string.Join(", ", told));
            Assert.That(told, Does.Contain(goblin)); Assert.That(told, Does.Not.Contain(trap), "Sold in the meantime.");
            CollectionAssert.AreEqual(new[] { (1, 1) }, Told(bench, goblin));
            Spend(bench, 900);
            Change(bench, Raise(bench, bench.Second, goblin, Goblin, 1, 2));
            // A party that finds the floor closed hears nothing of it and takes nothing away.
            Assert.That(bench.Admit(), Is.True);
            Assert.That(HeardBy(OnlyParty(bench)), Is.Empty); Assert.That(PartyField<int>(OnlyParty(bench), "GoalFloor"), Is.Zero);
            Assert.That(PartyField<VisitorGoal>(OnlyParty(bench), "Goal"), Is.Not.EqualTo(VisitorGoal.TargetFloor));
            Empty(bench); bench.Save();
            CollectionAssert.AreEqual(told, Known());
            Act(bench, FineNativeBootstrap.PlayerActionKind.FloorActivation);
            CollectionAssert.AreEqual(told, Known());
            Spend(bench, 900);
            Assert.That(bench.Admit(), Is.True);
            var heard = HeardBy(OnlyParty(bench)).Single();
            Assert.That((heard.Danger, Math.Round(heard.DangerCertainty, 6)), Is.EqualTo((1, .375)), "It is level 2 now, so the report counts half.");
            Assert.That(heard.Reward > 0, Is.EqualTo(told.Contains(loot)));
        }

        // A party keeps its goal and what it had heard, whatever is told later. Saved and opened again every second, it decides like one
        // that never stopped.
        [Test, Timeout(840000)]
        public void H1FineAPartyDecidesByWhatItHeardWhenItCame()
        {
            var bench = TwoFloors(3);
            for (int visit = 0; visit < 12; visit++)
            {
                TellEverything(bench, 1000);
                RuntimeNow(bench).structureRuntime.ManaReserve = 900;
                bench.Save();
                var twin = bench.Twin(); twin.Saves = false;
                Assert.That(bench.Admit(), Is.True); Assert.That(twin.Admit(), Is.True);
                int run = RunOf(OnlyParty(bench));
                var heard = HeardBy(OnlyParty(bench)); var goal = PartyField<VisitorGoal>(OnlyParty(bench), "Goal");
                Assert.That((heard.Single().Danger, heard.Single().DangerCertainty), Is.EqualTo((3 + 1, 1d)), "Goblin level 3 and one trap.");
                // Everything that is known is forgotten a moment later.
                bench.Observe(); twin.Observe();
                TellEverything(bench, 0); TellEverything(twin, 0);
                bool down = false;
                bench.Saves = true;
                for (int second = 0; Inside(bench, run); second++)
                {
                    Assert.That(second, Is.LessThan(600));
                    CollectionAssert.AreEqual(heard, HeardBy(Party(bench, run))); Assert.That(PartyField<VisitorGoal>(Party(bench, run), "Goal"), Is.EqualTo(goal));
                    down |= PartyField<int>(Party(bench, run), "FloorOrdinal") == 1;
                    bench.Observe(); twin.Observe();
                    bench.AssertSameExecution(twin);
                }
                bench.Saves = false;
                TestContext.WriteLine($"run {run} goal {goal} went down {down}");
                if (down) return;
                Empty(bench);
            }
            Assert.Fail("No party went down.");
        }

        // A member falls on the first floor. The others decide with the average of the living, not with the one of everybody who came
        // (owner, 2027-01-01, after review 9).
        [Test, Timeout(840000)]
        public void H1FineAfterALossThePartyDecidesWithTheAverageOfTheLiving()
        {
            var bench = TwoFloors(3);
            string room = FirstRoom(bench);
            Spend(bench, 900);
            Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Goblin, 0, 0), Purchase(room, MonsterCategory, Goblin, 8, 0)));
            var phase = bench.Inputs.Configuration.PhaseSix;
            int tolerance = bench.Inputs.Progression.Visitors.Values.RiskTolerance, proved = 0;
            var current = typeof(FineDetachedForeground).GetMethod("CurrentParty", TimedAny);
            var skipped = new SortedDictionary<string, int>(StringComparer.Ordinal);
            for (int visit = 0; visit < 60 && proved < 3; visit++)
            {
                void Strength(int level) => ChangeMonsters(bench, monsters => monsters.With(monsters.Records.Select(record => new MonsterContinuityRecord(record.AssignmentId, level,
                    MaximumHealth(Goblin, level), false, new MonsterInvestment(record.Investment.BaseMana, 1,
                        Enumerable.Range(1, level - 1).Select(step => bench.Inputs.Progression.ProgressionMana(step, step + 1)))))));
                // The party heard of weak monsters and meets stronger ones. In turn, so that some visits cost a member, but not all of them.
                Strength(1);
                bench.Save();
                bench.Saves = false; // Why a party left is known until the game is closed.
                TellEverything(bench, 900);
                Strength(5 + visit % 12);
                RuntimeNow(bench).structureRuntime.ManaReserve = 900;
                Assert.That(bench.Admit(), Is.True);
                object party = OnlyParty(bench);
                int run = RunOf(party);
                var levels = RosterOf(party).Members.Select(member => member.Level).ToArray();
                // The second floor sounds a little too strong for everybody, so that every level changes the decision.
                var heard = new FloorTalk((int)Math.Ceiling(levels.Average()) + 2, 1, 0, 0);
                party.GetType().GetField("Heard", TimedAny).SetValue(party, new[] { heard });
                // Names, full health and how well it understands reports stay the same for the whole visit.
                var now = (RunParty)current.Invoke(bench.Dungeon.Core, new[] { party });
                for (int second = 0; Inside(bench, run); second++) { Assert.That(second, Is.LessThan(600)); bench.Observe(); }
                var made = bench.Dungeon.Core.TerminalFor(run).Decisions.FirstOrDefault();
                string Prove()
                {
                    if (made == null) return "no decision";
                    bool[] lives = made.MemberHealth.Select(health => health > 0).ToArray();
                    if (lives.All(one => one)) return "nobody fell";
                    if (made.Reason == "run.floor.exit_blocked") return "no room below";
                    double living = levels.Where((_, member) => lives[member]).Average(), everybody = levels.Average();
                    if (living == everybody) return "the same average";
                    double Survive(double level)
                    {
                        var seen = FloorTransitionPerceptionResolver.Resolve(heard, level, tolerance, now.IntelligenceInterpretationFactor, phase);
                        var members = now.Members.OrderBy(member => member.MemberOrdinal).ToArray();
                        double health = members.Where((_, member) => lives[member]).Average(member => (double)made.MemberHealth[member.MemberOrdinal] / member.MaxHealth);
                        double condition = phase.ConditionHealthWeight * health + phase.SurvivorFractionWeight * lives.Count(one => one) / lives.Length;
                        return Math.Max(0, Math.Min(1, condition - phase.SurvivabilityThreatPenalty * (phase.PerceivedDangerWeight * seen.DangerShare.Value + phase.UncertaintyWeight * seen.Uncertainty)));
                    }
                    TestContext.WriteLine($"run {run}: levels {string.Join(",", levels)}, left {lives.Count(one => one)}, living {living:F2}, everybody {everybody:F2}, danger {heard.Danger}, " +
                        $"expected {made.ExpectedSurvivability:F4}, by the living {Survive(living):F4}, by everybody {Survive(everybody):F4}, {made.Reason}");
                    if (Survive(living) == Survive(everybody)) return "the same answer";
                    Assert.That(made.ExpectedSurvivability, Is.EqualTo(Survive(living)).Within(1e-12));
                    Assert.That(made.ExpectedSurvivability, Is.Not.EqualTo(Survive(everybody)).Within(1e-9));
                    proved++;
                    return "proved";
                }
                string what = Prove();
                skipped[what] = (skipped.TryGetValue(what, out int count) ? count : 0) + 1;
                Empty(bench);
                bench.Saves = true; bench.Save();
            }
            TestContext.WriteLine("VISITS " + string.Join(", ", skipped.Select(pair => pair.Key + " " + pair.Value)));
            Assert.That(proved, Is.EqualTo(3), "Too few parties lost a member and still decided: " + string.Join(", ", skipped.Select(pair => pair.Key + " " + pair.Value)));
        }

        // A goal that does not exist or does not fit, and reports that nobody can have given: never saved, and the save before stays.
        [Test, Timeout(600000)]
        public void H1FineAnImpossibleGoalOrReportIsNeverSaved()
        {
            var bench = TwoFloors(3);
            TellEverything(bench, 1000);
            Assert.That(bench.Admit(), Is.True);
            bench.Save();
            byte[] before = File.ReadAllBytes(bench.Path);
            object party = OnlyParty(bench);
            object Field(string name) => party.GetType().GetField(name, TimedAny).GetValue(party);
            void Set(string name, object value) => party.GetType().GetField(name, TimedAny).SetValue(party, value);
            object goal = Field("Goal"), floor = Field("GoalFloor"), heard = Field("Heard");
            var cases = new List<(string What, VisitorGoal Goal, int Floor, FloorTalk[] Heard)>();
            var fine = (FloorTalk[])heard;
            foreach (var (what, wrong, at) in new[] { ("unknown goal", (VisitorGoal)3, 1), ("negative goal", (VisitorGoal)(-1), 0), ("first floor is the second", VisitorGoal.FirstFloor, 1),
                ("the target is the first floor", VisitorGoal.TargetFloor, 0), ("the target does not exist", VisitorGoal.TargetFloor, 2), ("the deepest is not the deepest", VisitorGoal.DeepestFloor, 0) })
                cases.Add((what, wrong, at, fine));
            foreach (var (what, talk) in new[] { ("danger too high", new FloorTalk(21, 1, 0, 0)), ("danger below 0", new FloorTalk(-1, 1, 0, 0)), ("reward too high", new FloorTalk(0, 0, 21, 1)),
                ("more than sure", new FloorTalk(5, 1.01, 0, 0)), ("less than unsure", new FloorTalk(0, 0, 5, -.1)), ("no number", new FloorTalk(5, double.NaN, 0, 0)),
                ("danger that nobody told", new FloorTalk(5, 0, 0, 0)), ("told of no danger", new FloorTalk(0, .5, 0, 0)), ("reward that nobody told", new FloorTalk(0, 0, 5, 0)), ("told of no reward", new FloorTalk(0, 0, 0, .5)) })
                cases.Add((what, VisitorGoal.TargetFloor, 1, new[] { talk }));
            cases.Add(("a floor is missing", VisitorGoal.TargetFloor, 1, Array.Empty<FloorTalk>())); cases.Add(("a floor too many", VisitorGoal.TargetFloor, 1, new[] { fine[0], fine[0] }));
            foreach (var (what, wrong, at, talks) in cases)
            {
                Set("Goal", wrong); Set("GoalFloor", at); Set("Heard", talks);
                Assert.Catch<Exception>(() => bench.Save(), what);
                CollectionAssert.AreEqual(before, File.ReadAllBytes(bench.Path), what);
            }
            Set("Goal", goal); Set("GoalFloor", floor); Set("Heard", heard);
            bench.Save();
        }
    }
}
#endif
