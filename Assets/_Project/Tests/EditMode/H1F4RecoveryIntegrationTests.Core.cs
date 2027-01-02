#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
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
    }
}
#endif
