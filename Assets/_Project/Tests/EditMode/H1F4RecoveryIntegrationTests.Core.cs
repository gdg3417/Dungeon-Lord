#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // The Core, and the research that opens the second floor and side branches (milestone 4, step 1).
    public partial class H1F4RecoveryIntegrationTests
    {
        const string Analysis = "research.project.m7_a2_scaffold", CoreTwo = "research.project.core_2", CoreThree = "research.project.core_3",
            Fundamentals = "ac_000", Permit = "ac_100", Branching = "ac_300";

        static PlayerResearchActionHandler Study(OccupiedRootBench bench, string id) =>
            ResearchHandler(bench, id, () => OccupiedRootBench.RuntimeOf(bench.Dungeon.Core), stage =>
            {
                var trial = bench.Dungeon.Copy();
                trial.Apply(FineNativeBootstrap.PlayerActionKind.Research, null, bench.Validated, stage);
                bench.Dungeon = trial;
                bench.Save();
            });
        static void FinishStudies(OccupiedRootBench bench)
        {
            var trial = bench.Dungeon.Copy();
            trial.Apply(FineNativeBootstrap.PlayerActionKind.Research, null, bench.Validated, runtime => GameRoot.FinishPreviewResearch(runtime, bench.Inputs));
            bench.Dungeon = trial;
            bench.Save();
        }
        static double Holds(OccupiedRootBench bench) => bench.Inputs.Economy.At(RuntimeNow(bench).completedResearch).ManaCapacity;
        static bool MayStart(OccupiedRootBench bench, string id) =>
            bench.Inputs.ResearchProjects.TryProject(id, out var project) && project.MeetsPrerequisites(RuntimeNow(bench));
        static void NotYet(OccupiedRootBench bench, params string[] ids)
        {
            foreach (string id in ids)
            {
                Assert.That(MayStart(bench, id), Is.False, id);
                double before = WalletOf(bench);
                Assert.That(Assert.Throws<InvalidOperationException>(() => Study(bench, id).StartPaid(), id).Message, Does.StartWith("ui."), id);
                Assert.That(WalletOf(bench), Is.EqualTo(before));
            }
        }

        [Test]
        public void H1FineTheNewResearchHasTheApprovedPricesAndConditions()
        {
            var projects = OccupiedRootBench.Build(single: true).Inputs.ResearchProjects;
            foreach (var (id, mana, minutes, needs, built, open) in new[] { (Fundamentals, 35, 5, Analysis, 0, 0), (Permit, 150, 25, Fundamentals, 0, 1),
                (Branching, 60, 10, Fundamentals, 0, 0), (CoreTwo, 100, 15, Analysis, 1, 0), (CoreThree, 250, 30, CoreTwo, 2, 0) })
            {
                Assert.That(projects.TryProject(id, out var project), Is.True, id);
                Assert.That((project.Timing.ManaCost, project.Timing.RequiredUnits, project.PrerequisiteProjectId, project.BuiltFloor, project.OpenFloor, project.SlotId),
                    Is.EqualTo(((long)mana, minutes * 60L * projects.UnitsPerSecond, needs, built, open, ResearchProjectCatalog.GeneralSlotId)), id);
                Assert.That(project.Timing.AllowsOffline, Is.True, id);
                AssertPlayerText(project.NameKey); AssertPlayerText(project.DescriptionKey);

                // With everything, then without each condition by itself.
                SavedSpatialFloor Floor(int index, FloorActivationState state) => new SavedSpatialFloor { FloorIndex = index, ActivationState = state };
                SaveData With(string[] claimed, params SavedSpatialFloor[] floors) => new SaveData { completedResearch = new CompletedResearchState { ProjectIds = claimed }, spatialFloors = floors };
                Assert.That(project.MeetsPrerequisites(With(new[] { needs }, Floor(0, FloorActivationState.Active), Floor(1, FloorActivationState.Inactive))), Is.True, id);
                Assert.That(project.MeetsPrerequisites(With(Array.Empty<string>(), Floor(0, FloorActivationState.Active), Floor(1, FloorActivationState.Active))), Is.False, id);
                Assert.That(project.MeetsPrerequisites(With(new[] { needs }, Floor(0, FloorActivationState.Active))), Is.EqualTo(built != 2), id);
                Assert.That(project.MeetsPrerequisites(With(new[] { needs }, Floor(0, FloorActivationState.Inactive), Floor(1, FloorActivationState.Active))), Is.EqualTo(open == 0), id);
                Assert.That(project.MeetsPrerequisites(With(new[] { needs })), Is.EqualTo(built == 0 && open == 0), id);
            }
            foreach (string never in new[] { "ac_200", "ct_100" }) Assert.That(projects.TryProject(never, out _), Is.False, never);
        }

        // The whole way in a new dungeon, without any unlocked research: the Core, the permit, the second floor and side branches.
        [Test, Timeout(840000)]
        public void H1FineANewDungeonReachesTheSecondFloorAndTheHighestCore()
        {
            var bench = OccupiedRootBench.Build(single: true, fresh: true);
            Assert.That(RuntimeNow(bench).completedResearch.ProjectIds, Is.Empty);
            Spend(bench, 300);
            string room = FirstRoom(bench);
            Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Goblin, 0, 0), Purchase(room, LootCategory, Cache, 16, 16)));
            string[] all = { CoreTwo, CoreThree, Fundamentals, Permit, Branching };
            NotYet(bench, all);
            Assert.That(bench.Admit(), Is.True); Empty(bench);

            // Paid, finished and claimed. The claim gives no mana. Until then nothing changes.
            void Do(string id, int price)
            {
                Spend(bench, 900);
                double holds = Holds(bench);
                Study(bench, id).StartPaid();
                Assert.That(WalletOf(bench), Is.EqualTo(900 - price), id);
                Assert.Throws<InvalidOperationException>(() => Study(bench, id).Claim(), "Not finished.");
                FinishStudies(bench);
                Assert.That(Assert.Throws<InvalidOperationException>(() => FinishStudies(bench)).Message, Is.EqualTo("ui.native.preview.no_research"));
                Assert.That(Holds(bench), Is.EqualTo(holds), "Finished is not claimed.");
                Study(bench, id).Claim();
                Assert.That(WalletOf(bench), Is.EqualTo(900 - price), id);
                Assert.That(RuntimeNow(bench).completedResearch.ProjectIds, Does.Contain(id));
            }
            NotYet(bench, all);
            Do(Analysis, 10);
            NotYet(bench, CoreThree, Permit, Branching);
            Assert.That(() => Act(bench, FineNativeBootstrap.PlayerActionKind.FloorShell), Throws.InstanceOf<Exception>().With.Message.EqualTo(FloorConstructionResearchAuthority.ResearchRequiredReason));
            Do(CoreTwo, 100); Assert.That(Holds(bench), Is.EqualTo(1500));
            NotYet(bench, CoreThree);
            Do(Fundamentals, 35); Do(Branching, 60); Do(Permit, 150);
            NotYet(bench, CoreThree);
            Spend(bench, 1400);
            Act(bench, FineNativeBootstrap.PlayerActionKind.FloorShell);
            Assert.That(WalletOf(bench), Is.EqualTo(950), "The floor costs 450.");
            Do(CoreThree, 250); Assert.That(Holds(bench), Is.EqualTo(2200), "The floor may still be closed.");
        }

        // More than the Core holds: nothing is refused, nothing is lost and nothing is added, until it is below the limit.
        [Test, Timeout(840000)]
        public void H1FineMoreManaThanTheCoreHoldsIsKept()
        {
            var bench = OccupiedRootBench.Build(single: true);
            string room = FirstRoom(bench), floor = bench.First;
            Spend(bench, 900);
            Change(bench, BuyItems(bench, floor, Purchase(room, LootCategory, Cache, 16, 16), Purchase(room, MonsterCategory, Goblin, 0, 0)));
            string goblin = At(bench, floor, 0, 0);
            Change(bench, Store(bench, floor, goblin));
            Spend(bench, 1400);
            Assert.That(Holds(bench), Is.EqualTo(1000));
            Assert.That(bench.Admit(), Is.True); Empty(bench);
            for (int second = 0; second < 60; second++) bench.Observe();
            Empty(bench);
            Assert.That(WalletOf(bench), Is.EqualTo(1400), "Neither visits nor income.");
            Release(bench.Path);
            var play = OpenPreview(PreviewSetup(bench, new LiveClock(0) { WallSeconds = bench.Wall.Seconds + 7200 }));
            Assert.That(WalletOf(play), Is.EqualTo(1400), "Nor time away.");
            Assert.That(play.Live.Latest.Away.Changes.ManaEarned, Is.Zero);
            Assert.That(play.Close(), Is.True, play.Live.Diagnostic);

            bench = OccupiedRootBench.Build(single: true);
            room = FirstRoom(bench);
            Spend(bench, 900);
            Change(bench, BuyItems(bench, floor, Purchase(room, MonsterCategory, Goblin, 0, 0)));
            goblin = At(bench, floor, 0, 0);
            Spend(bench, 1400);
            Change(bench, GiveUp(bench, floor, goblin, Goblin, 1));
            Assert.That(WalletOf(bench), Is.EqualTo(1400), "Nor a refund.");
            Change(bench, BuyItems(bench, floor, Purchase(room, LootCategory, Cache, 16, 16)));
            Assert.That(WalletOf(bench), Is.EqualTo(1400 - PriceOf(bench, Cache)));
            // The next Core level has room for it: from the claim on it earns again, up to the new limit.
            Learn(bench, Permit, Analysis, CoreTwo);
            Assert.That(Holds(bench), Is.EqualTo(1500));
            double before = WalletOf(bench);
            for (int second = 0; second < 30; second++) bench.Observe();
            Assert.That(WalletOf(bench), Is.GreaterThan(before));
            Spend(bench, 1499.99);
            for (int second = 0; second < 30; second++) bench.Observe();
            Assert.That(WalletOf(bench), Is.EqualTo(1500));
        }

        // Closing the second floor takes nothing away from the Core.
        [Test, Timeout(600000)]
        public void H1FineClosingTheSecondFloorKeepsTheCore()
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 900);
            Change(bench, BuyItems(bench, bench.First, Purchase(FirstRoom(bench), LootCategory, Cache, 16, 16)));
            Assert.That(bench.Admit(), Is.True); Empty(bench);
            Learn(bench, Permit, Analysis, CoreTwo, CoreThree);
            Spend(bench, 2100);
            double Rate()
            {
                var passive = (Economy.CanonicalPassiveManaService)typeof(FineDetachedForeground).GetField("passive", TimedAny).GetValue(bench.Dungeon.Core);
                return passive.ResolveRate(RuntimeNow(bench), bench.Inputs.Configuration).ManaPerHour;
            }
            Assert.That((Holds(bench), Rate()), Is.EqualTo((2200d, 8 * 60d)));
            Act(bench, FineNativeBootstrap.PlayerActionKind.FloorClosing);
            Assert.That((Holds(bench), Rate()), Is.EqualTo((2200d, 7 * 60d)));
            Assert.That(WalletOf(bench), Is.EqualTo(2100));
            Assert.That(MayStart(bench, CoreThree), Is.True, "Built is enough.");
        }

        // Each Core level is full at its own limit, and not before: what a visit earns, what comes back for a monster and for a room, and
        // the time away (owner, 2027-01-01, after review 9).
        [Test, Timeout(840000)]
        public void H1FineEveryCoreFillsUpToItsOwnLimit([Values(2, 3)] int level)
        {
            string[] claimed = new[] { Analysis, Permit, CoreTwo, CoreThree }.Take(level + 1).ToArray();
            double limit = level == 2 ? 1500 : 2200;
            var bench = OccupiedRootBench.Build();
            string room = FirstRoom(bench);
            Spend(bench, 900);
            Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Goblin, 0, 0), Purchase(room, LootCategory, Cache, 16, 16)));
            Assert.That(bench.Admit(), Is.True); Empty(bench);
            Learn(bench, claimed);
            Assert.That(Holds(bench), Is.EqualTo(limit));

            // A visit that ends with this much room left. What it earned is the same kind of number in each case.
            RunActiveManaReport Visit(double left)
            {
                bench.Saves = false;
                int before = RuntimeNow(bench).runHistory.NextRunSequence;
                Assert.That(bench.Admit(), Is.True);
                int run = RunOf(OnlyParty(bench));
                for (int second = 0; Inside(bench, run); second++)
                {
                    Assert.That(second, Is.LessThan(600));
                    RuntimeNow(bench).structureRuntime.ManaReserve = limit - left;
                    bench.Observe();
                    Assert.That(WalletOf(bench), Is.LessThanOrEqualTo(limit));
                }
                var report = bench.Dungeon.Core.TerminalFor(run).Mana;
                Empty(bench); bench.Saves = true; bench.Save();
                return report;
            }
            bool Earned(RunActiveManaReport report) => report.DeathMana + report.DamageMana > 2;
            int earned = 0;
            foreach (double left in new[] { 400d, 1d, 0d })
            {
                RunActiveManaReport report;
                int tries = 0;
                do { report = Visit(left); Assert.That(++tries, Is.LessThan(20), "No visit earned anything."); } while (!Earned(report));
                double gross = report.DeathMana + report.DamageMana;
                TestContext.WriteLine($"CORE {level}: {left} left, earned {gross}, credited {report.Credited}, now {report.WalletAfter}");
                Assert.That(report.Credited, Is.EqualTo(Math.Min(gross, limit - report.WalletBefore)).Within(1e-9));
                if (left == 1) Assert.That(report.WalletAfter, Is.EqualTo(limit));
                if (left == 0) Assert.That(report.Credited, Is.Zero);
                earned++;
            }
            Assert.That(earned, Is.EqualTo(3));

            // A monster that is given up.
            foreach (double left in new[] { 400d, 1d, 0d })
            {
                Spend(bench, 900);
                Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Goblin, 8, 0)));
                string goblin = At(bench, bench.First, 8, 0);
                double back = MonsterProgressionRules.Load().RetirementRefund(MonsterOf(bench, goblin).Investment);
                Assert.That(back, Is.GreaterThan(1));
                Spend(bench, limit - left);
                Change(bench, GiveUp(bench, bench.First, goblin, Goblin, 1));
                Assert.That(WalletOf(bench), Is.EqualTo(limit - left + Math.Min(back, left)).Within(1e-9), "monster " + left);
            }

            // A room that is removed again.
            foreach (double left in new[] { 400d, 1d, 0d })
            {
                Spend(bench, 900);
                string added = SecondRoom(bench, out var build);
                Build(bench, build.Steps);
                double paid = 900 - WalletOf(bench);
                build = new Builder(bench);
                build.Remove(added);
                build.Move(build.Fixed(FixedSpatialStructureKind.CompletionTerminal), 5, 10);
                build.Connect(room, "exit");
                Spend(bench, limit - left);
                Build(bench, build.Steps);
                Assert.That(WalletOf(bench), Is.EqualTo(limit - left + Math.Min(Math.Floor(paid * RefundShare), left)).Within(1e-9), "room " + left);
            }

            // Two hours away, each time two hours after the time before.
            int hours = 0;
            foreach (double left in new[] { 1400d, 1d, 0d })
            {
                Spend(bench, limit - left);
                var away = OpenPreview(PreviewSetup(bench, new LiveClock(0) { WallSeconds = bench.Wall.Seconds + 3600 * (hours += 2) }));
                var changes = away.Live.Latest.Away.Changes;
                TestContext.WriteLine($"CORE {level}: {left} left, away for {changes.ManaEarned}, now {WalletOf(away)}");
                Assert.That(changes.ManaCapacity, Is.EqualTo(limit));
                Assert.That(WalletOf(away), Is.EqualTo(limit - left + changes.ManaEarned).Within(1e-6).And.LessThanOrEqualTo(limit));
                if (left > 1) Assert.That(changes.ManaEarned, Is.GreaterThan(1)); else Assert.That(WalletOf(away), Is.EqualTo(limit));
                Assert.That(away.Close(), Is.True, away.Live.Diagnostic);
                Release(bench.Path); bench.Open();
            }
        }

        // The older way of playing settles a visit with the Core of the dungeon too, and not with the first one.
        [Test]
        public void TheOlderWayOfPlayingFillsTheCoreOfTheDungeon()
        {
            foreach (var (claimed, before, limit) in new[] { (Array.Empty<string>(), 999.9, 1000d), (Array.Empty<string>(), 1100d, 1100d),
                (new[] { CoreTwo }, 1100d, 1500d), (new[] { CoreTwo }, 1499.9, 1500d), (new[] { CoreTwo, CoreThree }, 1600d, 2200d), (new[] { CoreTwo, CoreThree }, 2199.9, 2200d) })
            {
                var h = new Harness(starterRoute: true, activeMana: true);
                h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
                var owned = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(h.Service.CanonicalSession.GetCurrentBytes(), ResearchContext(h.F, h.Inputs));
                Assert.That(owned.IsValid, Is.True, owned.Reason);
                h.Current.completedResearch = new CompletedResearchState { ProjectIds = claimed };
                h.Current.structureRuntime.ManaReserve = before;
                new RunSimulationService(h.Inputs.Configuration, h.Inputs.Loot).CalculatePhaseFiveBRun(h.Current, owned, h.F.Production,
                    RunPostureResolver.BalancedId, h.F.Profile.Canonical, h.Inputs);
                var report = h.Current.runHistory.LatestOutcome.ActiveMana;
                double gross = report.DeathMana + report.DamageMana;
                Assert.That(gross, Is.GreaterThan(.1));
                Assert.That(report.WalletAfter, Is.EqualTo(Math.Min(before + gross, limit)).Within(1e-9), claimed.Length + " " + before);
            }
        }
    }
}
#endif
