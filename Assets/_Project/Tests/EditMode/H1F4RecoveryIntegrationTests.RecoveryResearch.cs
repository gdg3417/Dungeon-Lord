#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Improved Recovery, and cheaper healing and trap repair (workshop 1, P6).
    public partial class H1F4RecoveryIntegrationTests
    {
        const string ImprovedRecovery = "research.project.improved_recovery";
        static string[] Ranks(string kind, int count) => Enumerable.Range(1, count).Select(rank => "research.project." + kind + "_" + new string('i', rank)).ToArray();

        [Test]
        public void H1FineRecoveryResearchReplacesTheRankBefore()
        {
            var projects = OccupiedRootBench.Build(single: true).Inputs.ResearchProjects;
            (bool, int, int) Terms(params string[] claimed)
            {
                var terms = projects.Restoration(new CompletedResearchState { ProjectIds = claimed });
                return (terms.HealsFully, terms.HealingDiscountPercent, terms.TrapDiscountPercent);
            }
            Assert.That(Terms(), Is.EqualTo((false, 0, 0)));
            Assert.That(Terms(ImprovedRecovery), Is.EqualTo((true, 0, 0)));
            for (int rank = 1; rank <= 3; rank++)
            {
                Assert.That(Terms(Ranks("recovery_efficiency", rank)), Is.EqualTo((false, rank * 5, 0)));
                Assert.That(Terms(Ranks("trap_repair_efficiency", rank)), Is.EqualTo((false, 0, rank * 5)));
            }
            Assert.That(Terms(Ranks("recovery_efficiency", 3).Skip(1).ToArray()), Is.EqualTo((false, 0, 0)), "Not without the first.");
            foreach (var (id, mana, minutes) in new[] { (ImprovedRecovery, 80, 20), (Ranks("recovery_efficiency", 1)[0], 65, 15), (Ranks("recovery_efficiency", 2)[1], 150, 45),
                (Ranks("recovery_efficiency", 3)[2], 300, 120), (Ranks("trap_repair_efficiency", 1)[0], 65, 15), (Ranks("trap_repair_efficiency", 2)[1], 150, 45), (Ranks("trap_repair_efficiency", 3)[2], 300, 120) })
            {
                Assert.That(projects.TryProject(id, out var project), Is.True, id);
                Assert.That((project.Timing.ManaCost, project.Timing.RequiredUnits), Is.EqualTo(((long)mana, minutes * 60L * projects.UnitsPerSecond)), id);
                AssertPlayerText(project.NameKey); AssertPlayerText(project.DescriptionKey);
            }
        }

        // A wounded survivor, a defeated monster and a used trap in a dungeon that is left alone. The order stays: first what must
        // be healed, then the trap, then with free mana the raised monster and, only with Improved Recovery, the survivor.
        [Test, Timeout(600000)]
        public void H1FineRecoveryResearchHealsFullyAndForLess([Values(0, 3)] int rank, [Values(false, true)] bool full)
        {
            var bench = OccupiedRootBench.Build(single: true, learned: Ranks("recovery_efficiency", rank).Concat(Ranks("trap_repair_efficiency", rank))
                .Concat(full ? new[] { ImprovedRecovery } : Array.Empty<string>()).ToArray());
            Spend(bench, 900);
            string room = FirstRoom(bench), floor = bench.First;
            Change(bench, BuyItems(bench, floor, Purchase(room, MonsterCategory, Goblin, 0, 0), Purchase(room, MonsterCategory, Goblin, 12, 12), Purchase(room, TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId, 6, 6)));
            Empty(bench);
            string survivor = At(bench, floor, 0, 0), defeated = At(bench, floor, 12, 12), trap = At(bench, floor, 6, 6);
            var core = bench.Dungeon.Core;
            var spatial = OccupiedRootBench.RuntimeOf(core).validatedCanonicalSpatialState;
            var rules = bench.Inputs.Monsters;
            var terms = bench.Inputs.ResearchProjects.Restoration(OccupiedRootBench.RuntimeOf(core).completedResearch);
            Assert.That((terms.HealsFully, terms.HealingDiscountPercent, terms.TrapDiscountPercent), Is.EqualTo((full, rank * 5, rank * 5)));
            int most = MaximumHealth(Goblin, 1), ready = rules.ReadinessForMaximum(most);
            double each = 1 - rank * .05;

            DungeonRestorationResult Restore(double wallet, out Dictionary<string, MonsterContinuityRecord> after)
            {
                var state = core.NativeContinuity.With(core.NativeContinuity.Records.Select(record => new MonsterContinuityRecord(record.AssignmentId, record.Level,
                    record.AssignmentId == survivor ? ready : 0, record.AssignmentId != survivor, record.Investment)));
                var result = MonsterContinuity.RestoreVacant(state, spatial, rules, wallet, new HashSet<string>(), bench.Inputs.TrapRestoration,
                    TrapApparatusState.InitializeUnproven(new[] { trap }).SetReady(trap, false), new CorridorContentAuthority(), terms);
                after = state.Records.ToDictionary(record => record.AssignmentId);
                return result;
            }
            long held = MonsterContinuity.RequiredReserve(spatial, rules, core.NativeContinuity);
            var rich = Restore(900, out var healed);
            Assert.That(healed[defeated].Health, Is.EqualTo(most)); Assert.That(healed[survivor].Health, Is.EqualTo(full ? most : ready));
            Assert.That(rich.MandatoryHealing, Is.EqualTo(ready * each).Within(1e-9));
            Assert.That(rich.OptionalHealing, Is.EqualTo((most - ready) * (full ? 2 : 1) * each).Within(1e-9));
            Assert.That(rich.TrapRestoration, Is.EqualTo(4 * each).Within(1e-9)); Assert.That(rich.Traps.IsReady(trap), Is.True);
            Assert.That(rich.Wallet, Is.EqualTo(900 - rich.MonsterHealing - rich.TrapRestoration).Within(1e-9));

            // Just enough for the raised monster: nothing of what is held back is used for the rest.
            var scarce = Restore(held + (ready + 4 + most - ready) * each + 1e-9, out healed);
            Assert.That(healed[defeated].Health, Is.EqualTo(most)); Assert.That(healed[survivor].Health, Is.EqualTo(ready));
            Assert.That(scarce.Wallet, Is.EqualTo(held).Within(1e-6).And.GreaterThanOrEqualTo(held));
            // Not enough to raise it: every mana is used, never more.
            var poor = Restore(2, out healed);
            Assert.That(healed[defeated].Health, Is.EqualTo((int)Math.Floor(2 / each))); Assert.That(poor.Wallet, Is.InRange(0, each));

            // The running dungeon uses it: it heals when a floor becomes empty, and before a party comes.
            ChangeMonsters(bench, monsters => monsters.With(monsters.Records.Select(record => new MonsterContinuityRecord(record.AssignmentId, record.Level, ready, false, record.Investment))));
            double before = WalletOf(bench);
            for (int second = 0; second < 120 && WalletOf(bench) == before && bench.Dungeon.Core.ObserveOccupiedFloors().Count == 0; second++) bench.Observe();
            if (bench.Dungeon.Core.ObserveOccupiedFloors().Count == 0) Assert.That(bench.Admit(), Is.True);
            Assert.That(bench.Dungeon.Core.NativeContinuity.Records.All(record => record.Health == (full ? most : ready)), Is.True,
                string.Join(",", bench.Dungeon.Core.NativeContinuity.Records.Select(record => record.Health)));
            bench.Save();
        }
    }
}
#endif
