#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Monsters of other sizes, the Zombie with its research, and what the player sees of a visit (Monsterology, step 1).
    // The Zombie lends its place in the data to the test sizes, so that no monster exists only for tests.
    public partial class H1F4RecoveryIntegrationTests
    {
        const string Zombie = MvpDungeonPlacementIds.ZombieOptionId, ZombieProject = "research.project.zombie";

        const string SizesInput = "ContentAuthoring/DungeonSpatialFineGeometry/fine_geometry.csv",
            SizesOutput = "Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json";

        // The production sizes, but the Zombie has this body and takes this much of a room.
        static byte[] SizedManifest(int width, int depth, int space)
        {
            string csv = File.ReadAllText(SizesInput, Encoding.UTF8).Replace("\r\n", "\n");
            string body = Zombie + ",Actor,2,2,5,24,18,,", place = Zombie + ",Monster,2,2,2,1,0,0,";
            StringAssert.Contains(body, csv); StringAssert.Contains(place, csv);
            csv = (csv.Replace(body, $"{Zombie},Actor,{width},{depth},5,24,18,,")
                .Replace(place, $"{Zombie},Monster,{space},{width},{depth},1,0,0,"));
            // The real export. It belongs to the Editor, which this assembly does not know.
            return (byte[])Type.GetType("DungeonBuilder.M0.Editor.DungeonSpatial.FineGeometryAuthoring, Assembly-CSharp-Editor", true)
                .GetMethod("Build", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { Encoding.UTF8.GetBytes(csv) });
        }

        static OccupiedRootBench SizedBench(int width, int depth, int space)
        {
            byte[] manifest = SizedManifest(width, depth, space);
            FineSuccessorRegistry.TestManifestSha256 = SpatialContractSha256.Compute(manifest);
            return OccupiedRootBench.Build(single: true, manifest: manifest, learned: ZombieProject);
        }

        [TearDown]
        public void ApprovedSizesAgain() => FineSuccessorRegistry.TestManifestSha256 = null;

        static FineRoomPurchase Turned(FineRoomPurchase item, int quarterTurns) { item.Location.QuarterTurns = quarterTurns; return item; }

        static (int Width, int Depth) Extent(IEnumerable<FineCell> cells) =>
            (cells.Max(cell => cell.X) - cells.Min(cell => cell.X) + 1, cells.Max(cell => cell.Y) - cells.Min(cell => cell.Y) + 1);

        // Placed, turned, visited, fought, saved and opened again every second. Watch checks each tenth of a second that nobody
        // jumps, overlaps or leaves the room.
        [Test, Timeout(840000)]
        public void H1FineMonstersOfOtherSizesArePlacedTurnedWalkFightAndAreSaved([Values("1x2", "3x3", "5x5")] string size)
        {
            int width = size[0] - '0', depth = size[2] - '0';
            var bench = SizedBench(width, depth, 1);
            string room = FirstRoom(bench);
            Spend(bench, 5000);
            Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Zombie, 13, 14),
                Turned(Purchase(room, MonsterCategory, Zombie, 2, 14), 1), Purchase(room, LootCategory, Cache, 0, 0)));
            Spend(bench, 900);
            string straight = At(bench, bench.First, 13, 14), turned = At(bench, bench.First, 2, 14);
            Assert.That(Extent(bench.Dungeon.Footprints[straight]), Is.EqualTo((width, depth)));
            Assert.That(Extent(bench.Dungeon.Footprints[turned]), Is.EqualTo((depth, width)));
            Assert.That(bench.Dungeon.Footprints[straight].Count, Is.EqualTo(width * depth));
            var watch = new Watch(bench);
            int visits = 0, hurt = 0;
            for (; visits < 4; visits++)
            {
                int run = NextParty(bench, () => watch.Play(1000));
                watch.Forget();
                for (int second = 0; Inside(bench, run); second++)
                {
                    Assert.That(second, Is.LessThan(300), Situation(Party(bench, run)));
                    watch.Play(1000, party => hurt += MotionOf(party).InspectCommitted().Count(body => !body.Adventurer && body.Health < 17));
                    // Saved, opened again and played on from the save.
                    bench.Save();
                    watch.Look();
                    foreach (string id in new[] { straight, turned })
                        if (Stand(bench).TryGetValue(id, out var place)) Assert.That(Extent(place.Cells), Is.EqualTo(Extent(bench.Dungeon.Footprints[id])), "It keeps its size.");
                }
                Spend(bench, 900);
            }
            TestContext.WriteLine($"SIZE {size}: visits={visits} strikes={watch.Struck} hurt={hurt} steps={string.Join(",", watch.Steps.Values)}");
            Assert.That(watch.Steps.Count, Is.EqualTo(2), "Both walk."); Assert.That(watch.Struck, Is.GreaterThan(0)); Assert.That(hurt, Is.GreaterThan(0));
        }

        // What does not fit is refused with a reason, and nothing is paid.
        [Test, Timeout(600000)]
        public void H1FineABodyThatDoesNotFitIsRefusedClearly()
        {
            var bench = SizedBench(5, 5, 3);
            string room = FirstRoom(bench);
            Spend(bench, 5000);
            string Try(params FineRoomPurchase[] items) => Refused(bench, BuyItems(bench, bench.First, items));
            FineRoomPurchase Big(int x, int y) => Purchase(room, MonsterCategory, Zombie, x, y);
            Assert.That(Try(Big(15, 15)), Is.Null, "The last place that fits.");
            Assert.That(Try(Big(16, 15)), Is.EqualTo(FineNativeRoomContent.OutsideBoundsReason));
            Assert.That(Try(Turned(Big(15, 16), 1)), Is.EqualTo(FineNativeRoomContent.OutsideBoundsReason));
            Assert.That(Try(Big(10, 10), Purchase(room, MonsterCategory, Goblin, 14, 14)), Is.Not.Null, "Two bodies at one place.");
            Assert.That(Try(Big(10, 10), Purchase(room, MonsterCategory, Goblin, 0, 0)), Is.Not.Null, "Three and two are more than the four places of the room.");
            Assert.That(WalletOf(bench), Is.EqualTo(5000)); Assert.That(bench.Dungeon.Placements, Is.Empty);

            bench = SizedBench(21, 2, 1);
            Spend(bench, 5000);
            for (int turn = 0; turn < 2; turn++)
                Assert.That(Refused(bench, BuyItems(bench, bench.First, Turned(Purchase(FirstRoom(bench), MonsterCategory, Zombie, 0, 0), turn))),
                    Is.EqualTo(FineNativeRoomContent.OutsideBoundsReason), "Longer than the room.");
        }

        // The game itself accepts only the approved sizes.
        [Test]
        public void H1FineOtherSizesAreOnlyForTests()
        {
            Assert.That(FineSuccessorRegistry.ManifestSha256, Is.EqualTo(FineSuccessorRegistry.ApprovedManifestSha256));
            Assert.That(SpatialContractSha256.Compute(File.ReadAllBytes(SizesOutput)), Is.EqualTo(FineSuccessorRegistry.ApprovedManifestSha256));
            Assert.That(SpatialContractSha256.Compute(SizedManifest(2, 2, 2)), Is.EqualTo(FineSuccessorRegistry.ApprovedManifestSha256));
        }

        // The Zombie needs its research. Then it is bought, raised, fights, and is saved like the other monsters.
        [Test, Timeout(600000)]
        public void H1FineTheZombieIsBoughtOnlyAfterItsResearch()
        {
            var bench = OccupiedRootBench.Build(single: true);
            string room = FirstRoom(bench);
            Spend(bench, 1000); // The store holds no more, and time does not go on with more.
            var buy = BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Zombie, 9, 14));
            Assert.That(Refused(bench, buy), Is.EqualTo(FineNativeRoomContent.ResearchNeededReason));
            // The room is still empty and nobody has visited: the research can start all the same.
            var research = ResearchHandler(bench, ZombieProject, () => OccupiedRootBench.RuntimeOf(bench.Dungeon.Core), stage =>
            {
                var trial = bench.Dungeon.Copy();
                trial.Apply(FineNativeBootstrap.PlayerActionKind.Research, null, bench.Validated, stage);
                bench.Dungeon = trial;
                bench.Save();
            });
            research.StartPaid();
            Assert.That(WalletOf(bench), Is.EqualTo(955), "45 mana.");
            Assert.That(Assert.Throws<InvalidOperationException>(() => research.Claim()).Message, Does.StartWith("ui.player_research."), "Not finished.");
            bench.Saves = false;
            for (int second = 0; second < 598; second++) bench.Observe();
            bench.Saves = true; bench.Save();
            Assert.Throws<InvalidOperationException>(() => research.Claim(), "Ten minutes, not less.");
            bench.Observe(4);
            Assert.That(Refused(bench, buy), Is.EqualTo(FineNativeRoomContent.ResearchNeededReason), "Finished is not claimed.");
            research.Claim();
            Change(bench, BuyItems(bench, bench.First, Purchase(room, LootCategory, Cache, 0, 16)));
            Spend(bench, 1000);
            Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Zombie, 9, 14)));
            Assert.That(WalletOf(bench), Is.EqualTo(965), "35 mana.");
            string zombie = At(bench, bench.First, 9, 14);
            Assert.That(MonsterOf(bench, zombie).Health, Is.EqualTo(17));
            for (int level = 1; level < 5; level++)
            {
                Spend(bench, 5000);
                Change(bench, Raise(bench, bench.First, zombie, Zombie, level, level + 1));
                Assert.That(WalletOf(bench), Is.LessThan(5000));
                Assert.That(MonsterOf(bench, zombie).Level, Is.EqualTo(level + 1));
            }
            Assert.That(Refused(bench, Raise(bench, bench.First, zombie, Zombie, 5, 6)), Is.Not.Null, "Level 5 is the end for now.");
            Spend(bench, 900);
            var watch = new Watch(bench);
            for (int visit = 0; visit < 3; visit++)
            {
                int run = NextParty(bench, () => watch.Play(1000));
                watch.Forget();
                for (int second = 0; Inside(bench, run); second++) { Assert.That(second, Is.LessThan(300)); watch.Play(1000); }
            }
            Assert.That(watch.Struck, Is.GreaterThan(0)); Assert.That(watch.Steps.ContainsKey(zombie), Is.True);
        }

        // The same handler and settings as GameRoot uses for a project.
        static PlayerResearchActionHandler ResearchHandler(OccupiedRootBench bench, string id, Func<SaveData> current, Action<Func<SaveData, PlayerResearchActionResult>> commit)
        {
            Assert.That(bench.Inputs.ResearchProjects.TryProject(id, out var project), Is.True);
            var boot = bench.Inputs.Bootstrap;
            return new PlayerResearchActionHandler(null,
                new ResearchPendingScaffoldConfig { enabled = true, ruleSourceId = boot.researchPendingScaffold.ruleSourceId, slotId = project.SlotId, projectId = project.Id },
                boot.researchProgressScaffold,
                new ResearchCompletionEligibilityScaffoldConfig { enabled = true, ruleSourceId = boot.researchCompletionEligibilityScaffold.ruleSourceId,
                    projectId = project.Id, requiredProgressUnits = project.Timing.RequiredUnits },
                boot.researchCompletionClaimScaffold, boot.researchVerificationScaffold, project.Id, new RestrictedActionGateService(),
                () => true, () => true, () => false, () => { }, stage => { commit(stage); return new PlayerResearchActionResult(); }, current)
            {
                TimingRules = bench.Inputs.ResearchTiming, Project = project, PaidStartAllowed = () => true, AllowLocalMvpActions = true,
                ProtectedResearchReserve = runtime => MonsterContinuity.RequiredReserve(runtime.validatedCanonicalSpatialState, bench.Context.MonsterRecovery, runtime.monsterContinuity)
            };
        }

        // Its resilience: 10 percent less damage when it has 30 percent of its health or less. No other monster of today has one.
        [Test]
        public void ZombieResilienceStartsExactlyAtItsThreshold()
        {
            var rules = ActualLevelCombatRules.Load();
            var zombie = rules.Resolve(Zombie, 1, requireEnabled: true);
            var mage = rules.Resolve("adventurer.class.mage", 1);
            Assert.That(zombie.MaxHealth, Is.EqualTo(17));
            var strong = rules.ResolveAttack(mage, Zombie, zombie, 6);
            var weak = rules.ResolveAttack(mage, Zombie, zombie, 5);
            Assert.That(weak.AppliedReduction - strong.AppliedReduction, Is.EqualTo(.1m), "5.1 of 17 is the threshold.");
            foreach (string other in new[] { Goblin, Skeleton })
                Assert.That(rules.ResolveAttack(mage, other, rules.Resolve(other, 1), 1).AppliedReduction,
                    Is.EqualTo(rules.ResolveAttack(mage, other, rules.Resolve(other, 1), 100).AppliedReduction));
        }

        // What the player sees of a visit changes nothing in it: the same dungeon, record for record, with and without.
        [Test, Timeout(840000)]
        public void H1FineAVisitIsTheSameWithAndWithoutItsSights()
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 5000);
            string first = FirstRoom(bench);
            Change(bench, BuyItems(bench, bench.First, Purchase(first, MonsterCategory, Goblin, 9, 15), Purchase(first, MonsterCategory, Skeleton, 3, 12),
                Purchase(first, TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId, 9, 8), Purchase(first, LootCategory, Cache, 14, 14)));
            Spend(bench, 900);
            var blind = bench.Twin();
            bench.Saves = false;
            long seen = 0; int blows = 0, traps = 0, defeats = 0;
            for (int second = 0; second < 400; second++)
            {
                blind.Dungeon.Core.RecordsSights = false;
                Assert.That(blind.Admit(), Is.EqualTo(bench.Admit()));
                blind.Dungeon.Core.RecordsSights = false;
                bench.Observe(); blind.Observe();
                Assert.That(blind.Dungeon.Core.RecentSights, Is.Empty, "It really records nothing.");
                foreach (var sight in bench.Dungeon.Core.RecentSights.Where(item => item.Number > seen))
                {
                    seen = sight.Number;
                    if (sight.Trap != null) traps++; else blows++;
                    if (sight.Defeated) defeats++;
                }
                if (second % 40 == 39) bench.AssertSameExecution(blind);
            }
            TestContext.WriteLine($"SIGHTS visits={bench.Admissions} blows={blows} traps={traps} defeats={defeats}");
            Assert.That(blows, Is.GreaterThan(20)); Assert.That(traps, Is.GreaterThan(0)); Assert.That(defeats, Is.GreaterThan(0));
            Assert.That(bench.Dungeon.Core.RecentSights.Count, Is.LessThanOrEqualTo(FineDetachedForeground.MaximumSights));
        }

        // Review 5 of PR 292, D1a: the save fails exactly when research starts or is claimed. Nothing is paid or given twice.
        [Test, Timeout(600000)]
        public void H1FineResearchWhoseSaveFailsIsNeitherPaidNorGivenTwice()
        {
            var bench = OccupiedRootBench.Build(single: true);
            PlaceUnchecked(bench, StarterItems(FirstRoom(bench)));
            Spend(bench, 500);
            var clock = new LiveClock(1);
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 60, unsaved: 120), clock);
            FineLiveDungeon.PlayerAction action = null;
            var handler = ResearchHandler(bench, ZombieProject, () => live.Latest.Runtime,
                stage => action = live.Request(FineNativeBootstrap.PlayerActionKind.Research, research: stage));
            SaveData Now() => live.Latest.Runtime;
            FineLiveDungeon.ActionState Ask(Action what)
            {
                what();
                Until(live, () => action.State != FineLiveDungeon.ActionState.Waiting, "the answer");
                if (action.State == FineLiveDungeon.ActionState.Done) Until(live, () => action.Shown, "the picture");
                return action.State;
            }
            void DriveFails(bool fails) => bench.Files.Timed = !fails ? null : (kind, path, starting) =>
            { if (starting && kind == "atomic replacement" && path == bench.Path) throw new IOException("Test: locked"); };
            // The drive goes away while the save is written: before or after the new save has replaced the old one.
            void DriveIsGone(bool replaced)
            {
                bool dead = false;
                bench.Files.Timed = (kind, path, starting) =>
                {
                    if (dead && starting) throw new IOException("Test: the drive is gone.");
                    if (kind == "atomic replacement" && path == bench.Path && starting != replaced) { dead = true; throw new IOException("Test: the drive is gone."); }
                };
            }
            FineLiveDungeon.ActionState Settle()
            {
                bench.Files.Timed = null;
                live.Retry();
                Until(live, () => live.Status == FineLiveDungeon.State.Running, "the dungeon to go on");
                return action.State;
            }
            int Known() => Now().completedResearch.ProjectIds.Count(id => id == ZombieProject);
            string OnDisk() => Convert.ToBase64String(File.ReadAllBytes(bench.Path));

            // Start. The save fails: not started, and no mana is gone. Then the drive is gone before the replacement.
            double mana = Now().structureRuntime.ManaReserve;
            string disk = OnDisk();
            DriveFails(true);
            Assert.That(Ask(() => handler.StartPaid()), Is.EqualTo(FineLiveDungeon.ActionState.NotSaved), action.Reason);
            Assert.That(OnDisk(), Is.EqualTo(disk));
            Assert.That(Now().researchProgress?.ProjectId, Is.Null.Or.Empty); Assert.That(Now().structureRuntime.ManaReserve, Is.GreaterThanOrEqualTo(mana));
            DriveIsGone(replaced: false);
            Assert.That(Ask(() => handler.StartPaid()), Is.EqualTo(FineLiveDungeon.ActionState.Unknown), action.Reason);
            Assert.That(Settle(), Is.EqualTo(FineLiveDungeon.ActionState.NotSaved));
            Assert.That(Now().researchProgress?.ProjectId, Is.Null.Or.Empty); Assert.That(Now().structureRuntime.ManaReserve, Is.GreaterThanOrEqualTo(mana));

            // The new save was already there: started and paid once. Asking again is refused and costs nothing.
            mana = Now().structureRuntime.ManaReserve;
            DriveIsGone(replaced: true);
            Assert.That(Ask(() => handler.StartPaid()), Is.EqualTo(FineLiveDungeon.ActionState.Unknown), action.Reason);
            Assert.That(Settle(), Is.EqualTo(FineLiveDungeon.ActionState.Done));
            Until(live, () => Now().researchProgress?.ProjectId == ZombieProject, "the started research");
            Assert.That(Now().structureRuntime.ManaReserve, Is.EqualTo(mana - 45).Within(5), "Paid once.");
            mana = Now().structureRuntime.ManaReserve;
            Assert.That(Ask(() => handler.StartPaid()), Is.EqualTo(FineLiveDungeon.ActionState.Refused));
            Assert.That(Now().structureRuntime.ManaReserve, Is.GreaterThanOrEqualTo(mana));
            Assert.That(live.Close(), Is.True, live.Diagnostic);

            // Finished: ten minutes later, as after an absence.
            Release(bench.Path);
            bench.Open();
            bench.Dungeon.Core.SettleAbsence(700 * UnixTimePoint.UnitsPerSecond);
            bench.Save();
            live = GoLive(bench, Reopen(bench), TimedSettings(interval: 60, unsaved: 120), clock);
            Until(live, () => live.Latest != null, "the first picture");

            // Claim. The same three endings: the Zombie is known exactly once, and the research is over exactly then.
            disk = OnDisk();
            DriveFails(true);
            Assert.That(Ask(() => handler.Claim()), Is.EqualTo(FineLiveDungeon.ActionState.NotSaved), action.Reason);
            Assert.That(OnDisk(), Is.EqualTo(disk));
            Assert.That(Known(), Is.Zero); Assert.That(Now().researchProgress.ProjectId, Is.EqualTo(ZombieProject), "It can still be claimed.");
            DriveIsGone(replaced: false);
            Assert.That(Ask(() => handler.Claim()), Is.EqualTo(FineLiveDungeon.ActionState.Unknown), action.Reason);
            Assert.That(Settle(), Is.EqualTo(FineLiveDungeon.ActionState.NotSaved));
            Assert.That(Known(), Is.Zero);
            DriveIsGone(replaced: true);
            Assert.That(Ask(() => handler.Claim()), Is.EqualTo(FineLiveDungeon.ActionState.Unknown), action.Reason);
            Assert.That(Settle(), Is.EqualTo(FineLiveDungeon.ActionState.Done));
            Until(live, () => Known() == 1, "the claimed research");
            Assert.That(Now().researchProgress?.ProjectId, Is.Null.Or.Empty);
            mana = Now().structureRuntime.ManaReserve;
            Assert.That(Ask(() => handler.Claim()), Is.EqualTo(FineLiveDungeon.ActionState.Refused));
            Assert.That(Ask(() => handler.StartPaid()), Is.EqualTo(FineLiveDungeon.ActionState.Refused), "Known already.");
            Assert.That(Known(), Is.EqualTo(1)); Assert.That(Now().structureRuntime.ManaReserve, Is.GreaterThanOrEqualTo(mana));
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            var saved = OccupiedRootBench.RuntimeOf(Proof(Reopen(bench)).Run().Core);
            Assert.That(saved.completedResearch.ProjectIds.Count(id => id == ZombieProject), Is.EqualTo(1));
        }

        // Review 6 of PR 293, E2: research in a dungeon that no visitor has seen yet also prepares the dungeon for visitors. When
        // that save fails, the preparation, the mana and the research are all as before; otherwise all three are new.
        [Test, Timeout(600000)]
        public void H1FineEarlyResearchPreparesTheDungeonAndPaysOnlyTogether()
        {
            var bench = OccupiedRootBench.Build(single: true);
            var clock = new LiveClock(1);
            (bool Prepared, bool Started, double Mana) Facts(FineDetachedForeground core)
            {
                var runtime = OccupiedRootBench.RuntimeOf(core);
                return (core.HasNativeLayout, runtime.researchProgress?.ProjectId == ZombieProject, runtime.structureRuntime.ManaReserve);
            }
            var before = Facts(Proof(Reopen(bench)).Run().Core);
            Assert.That((before.Prepared, before.Started), Is.EqualTo((false, false)), "No visitor has seen this dungeon.");
            foreach (string ending in new[] { "locked", "gone before", "gone after" })
            {
                bool dead = false, isNew = ending == "gone after";
                var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 60, unsaved: 120), clock);
                Until(live, () => live.Latest != null, "the first picture");
                FineLiveDungeon.PlayerAction action = null;
                var handler = ResearchHandler(bench, ZombieProject, () => live.Latest.Runtime,
                    stage => action = live.Request(FineNativeBootstrap.PlayerActionKind.Research, research: stage));
                bench.Files.Timed = (kind, path, starting) =>
                {
                    if (dead && starting) throw new IOException("Test: the drive is gone.");
                    if (kind != "atomic replacement" || path != bench.Path || starting == isNew) return;
                    dead = ending != "locked";
                    throw new IOException("Test: " + ending);
                };
                handler.StartPaid();
                Until(live, () => action.State != FineLiveDungeon.ActionState.Waiting, "the answer");
                Assert.That(action.State, Is.EqualTo(dead ? FineLiveDungeon.ActionState.Unknown : FineLiveDungeon.ActionState.NotSaved), ending + ": " + action.Reason);
                bench.Files.Timed = null;
                if (dead)
                {
                    live.Retry();
                    Until(live, () => live.Status == FineLiveDungeon.State.Running, "the dungeon to go on");
                }
                Assert.That(action.State, Is.EqualTo(isNew ? FineLiveDungeon.ActionState.Done : FineLiveDungeon.ActionState.NotSaved), ending);
                Assert.That(live.Close(), Is.True, live.Diagnostic);

                // The dungeon in memory and the one that is opened from the disk.
                var running = (FineNativeBootstrap.RunningDungeon)typeof(FineLiveDungeon).GetField("running", TimedAny).GetValue(live);
                foreach (var core in new[] { running.Core, Proof(Reopen(bench)).Run().Core })
                {
                    var after = Facts(core);
                    Assert.That((after.Prepared, after.Started), Is.EqualTo((isNew, isNew)), ending);
                    Assert.That(after.Mana, Is.EqualTo(before.Mana - (isNew ? 45 : 0)).Within(5), ending);
                }
            }
        }
    }
}
#endif
