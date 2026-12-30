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
    // Visitors of all levels in the running dungeon, and what they tell of it (Monsterology, step 3).
    public partial class H1F4RecoveryIntegrationTests
    {
        static DungeonReports ReportsOf(OccupiedRootBench bench) => bench.Dungeon.Core.Reports;
        static (int, int)[] Told(OccupiedRootBench bench, string id) => ReportsOf(bench).Things.Where(item => item.Thing.Id == id)
            .Select(item => (item.Thing.Level, item.Confirmed)).ToArray();
        static ActualAdmittedRoster RosterOf(object party) => PartyField<ActualAdmittedRoster>(party, "Roster");
        // One party from its arrival to its end, saved and opened again every ten seconds. Whether somebody came back.
        static bool PlayVisit(OccupiedRootBench bench, out int run)
        {
            // Another party may have come by itself.
            if (bench.Dungeon.Core.ObserveOccupiedFloors().Count == 0) Assert.That(bench.Admit(), Is.True);
            run = RunOf(OnlyParty(bench));
            int told = ReportsOf(bench).Returned;
            for (int second = 0; Inside(bench, run); second++)
            {
                Assert.That(second, Is.LessThan(400), Situation(Party(bench, run)));
                bench.Observe();
                if (second % 10 == 0) bench.Save();
            }
            bench.Save();
            return ReportsOf(bench).Returned > told;
        }

        [Test, Timeout(600000)]
        public void H1FineADungeonIsToldAsItWasMetAndALossIsKnownLater()
        {
            var bench = OccupiedRootBench.Build(single: true);
            bench.Saves = false;
            Spend(bench, 900);
            string room = FirstRoom(bench), floor = bench.First;
            Change(bench, BuyItems(bench, floor, Purchase(room, MonsterCategory, Goblin, 9, 12), Purchase(room, LootCategory, Cache, 16, 16)));
            string goblin = At(bench, floor, 9, 12), cache = At(bench, floor, 16, 16);
            var told = bench.Dungeon.Core.ObserveToldDungeon();
            Assert.That((told.Returned, told.StrongestKind, told.MissingLevel, told.ExpectedLowest, told.ExpectedHighest), Is.EqualTo((0, (string)null, 0, 1, 3)));

            // The Goblin falls and is raised while the party is still inside. The party tells the level that it met.
            Assert.That(bench.Admit(), Is.True);
            int run = RunOf(OnlyParty(bench)); bool raised = false;
            Assert.That(RosterOf(OnlyParty(bench)).Members.All(member => member.Level <= 20), Is.True);
            for (int second = 0; Inside(bench, run); second++)
            {
                Assert.That(second, Is.LessThan(400));
                if (!raised && !bench.Dungeon.Core.MayStillMeet(goblin) && Party(bench, run) is object party && MotionOf(party) != null)
                { Change(bench, Raise(bench, floor, goblin, Goblin, 1, 2)); raised = Inside(bench, run); }
                bench.Observe();
            }
            Assert.That(raised, Is.True); bench.Save();
            Assert.That(ReportsOf(bench).Returned, Is.EqualTo(1));
            CollectionAssert.AreEqual(new[] { (1, 1) }, Told(bench, goblin)); Assert.That(MonsterOf(bench, goblin).Level, Is.EqualTo(2));
            CollectionAssert.AreEqual(new[] { (0, 1) }, Told(bench, cache));
            told = bench.Dungeon.Core.ObserveToldDungeon();
            Assert.That((told.StrongestKind, told.StrongestLevel, told.StrongestCertainty, told.Loot > 0), Is.EqualTo((Goblin, 1, 37, true)));

            // The next one meets it as it is now.
            Assert.That(PlayVisit(bench, out _), Is.True);
            CollectionAssert.AreEqual(new[] { (2, 1) }, Told(bench, goblin)); CollectionAssert.AreEqual(new[] { (0, 2) }, Told(bench, cache));

            // Two Archers of level 20 let few visitors come back. Of a lost party the dungeon hears only from the next one.
            Spend(bench, 900);
            Change(bench, BuyItems(bench, floor, Purchase(room, MonsterCategory, Goblin, 12, 12)));
            string second20 = At(bench, floor, 12, 12);
            ChangeMonsters(bench, monsters => monsters.With(monsters.Records.Select(record => new MonsterContinuityRecord(record.AssignmentId, 20,
                MaximumHealth(GoblinArcher, 20), false, new MonsterInvestment(record.Investment.BaseMana, 1, Enumerable.Range(1, 19).Select(level =>
                    bench.Inputs.Progression.ProgressionMana(level, level + 1)), new[] { new ProfilePayment(GoblinArcher, 12) }), false, GoblinArcher))));
            bench.Save();
            int lost = 0;
            for (int visit = 0; lost == 0 && visit < 12; visit++)
            {
                if (!PlayVisit(bench, out run)) lost = run;
                TestContext.WriteLine($"run {run} lost={lost} told={string.Join(" ", ReportsOf(bench).Things.Select(item => item.Thing.Level + "/" + item.Confirmed))}");
            }
            Assert.That(lost, Is.Positive, "One party falls.");
            Assert.That((ReportsOf(bench).LostVisit, ReportsOf(bench).MissingLevel), Is.EqualTo((lost, 0)));
            int level = ReportsOf(bench).LostLevel;
            Change(bench, Store(bench, floor, goblin, second20));
            Assert.That(PlayVisit(bench, out _), Is.True);
            Assert.That((ReportsOf(bench).LostVisit, ReportsOf(bench).MissingLevel), Is.EqualTo((0, level)));
            Assert.That(bench.Dungeon.Core.ObserveToldDungeon().MissingLevel, Is.EqualTo(level));
            Assert.That(Told(bench, goblin), Is.Empty, "Nobody finds it any longer.");
            Assert.That(PlayVisit(bench, out _), Is.True);
            Assert.That(ReportsOf(bench).MissingLevel, Is.Zero);
        }

        // From an unknown dungeon to visitors of every level by play alone: the monsters are raised step by step, and only what the
        // visitors tell of them brings stronger ones (DL-GAME-037).
        [Test, Timeout(900000)]
        public void H1FineAStrongerDungeonDrawsStrongerVisitorsUpToTheHighestLevel()
        {
            var bench = OccupiedRootBench.Build(single: true);
            bench.Saves = false;
            Spend(bench, 900);
            string room = FirstRoom(bench), floor = bench.First;
            Change(bench, BuyItems(bench, floor, Purchase(room, MonsterCategory, Goblin, 9, 12), Purchase(room, MonsterCategory, Goblin, 12, 9),
                Purchase(room, LootCategory, MvpDungeonPlacementIds.GlitteringHoardOptionId, 15, 15)));
            var highest = new List<int>(); int lost = 0;
            foreach (int level in new[] { 1, 5, 10, 15, 20 })
            {
                Empty(bench);
                ChangeMonsters(bench, monsters => monsters.With(monsters.Records.Select(record => new MonsterContinuityRecord(record.AssignmentId, level,
                    MaximumHealth(Goblin, level), false, new MonsterInvestment(record.Investment.BaseMana, 1, Enumerable.Range(1, level - 1).Select(step =>
                        bench.Inputs.Progression.ProgressionMana(step, step + 1)))))));
                var levels = new List<int>(); int before = lost;
                for (int visit = 0; visit < 20; visit++)
                {
                    if (bench.Dungeon.Core.ObserveOccupiedFloors().Count == 0) Assert.That(bench.Admit(), Is.True);
                    int run = RunOf(OnlyParty(bench)), told = ReportsOf(bench).Returned;
                    levels.Add(RosterOf(OnlyParty(bench)).Members.Max(member => member.Level));
                    for (int second = 0; Inside(bench, run); second++) { Assert.That(second, Is.LessThan(400)); bench.Observe(); }
                    if (ReportsOf(bench).Returned == told) lost++;
                }
                highest.Add(levels.Max());
                var talk = bench.Dungeon.Core.ObserveToldDungeon();
                TestContext.WriteLine($"WAY monsters {level}: highest member per party {string.Join(",", levels)}; lost {lost - before}; expected {talk.ExpectedLowest}-{talk.ExpectedHighest}; " +
                    $"mana {WalletOf(bench):F0}");
            }
            bench.Save();
            Assert.That(highest[1], Is.GreaterThanOrEqualTo(6)); Assert.That(highest[2], Is.GreaterThanOrEqualTo(11)); Assert.That(highest.Max(), Is.EqualTo(20));
        }

        // An elite has more health than its class and level allow. It fights on after every reopening like one that never stopped.
        [Test, Timeout(600000)]
        public void H1FineAnEliteFightsTheSameAfterEveryReopening()
        {
            var bench = OccupiedRootBench.Build(single: true);
            bench.Saves = false;
            Spend(bench, 900);
            string room = FirstRoom(bench), floor = bench.First;
            Change(bench, BuyItems(bench, floor, Purchase(room, MonsterCategory, Goblin, 9, 12), Purchase(room, LootCategory, Cache, 16, 16)));
            // Which visitors are elite follows from the number of the visit.
            const int withElite = 5;
            for (int run = 1; run < withElite; run++) PlayVisit(bench, out _);
            bench.Dungeon.Core.SetPreviewReports(1000);
            bench.Save();
            var twin = bench.Twin(); twin.Saves = false; bench.Saves = true;
            Assert.That(bench.Admit(), Is.True); Assert.That(twin.Admit(), Is.True);
            var elite = RosterOf(OnlyParty(bench)).Members.Single(member => member.Elite);
            int plain = bench.Inputs.Progression.Combat.Resolve(elite.ClassId, elite.Level).MaxHealth, healthy = 0;
            for (int second = 0; Inside(bench, withElite); second++)
            {
                Assert.That(second, Is.LessThan(400));
                bench.Observe(); twin.Observe();
                bench.AssertSameExecution(twin);
                if (!Inside(bench, withElite)) break;
                var party = Party(bench, withElite);
                Assert.That(RosterOf(party).Members.Single(member => member.Elite).Id, Is.EqualTo(elite.Id));
                Assert.That(bench.Dungeon.Core.ObserveConfirmedFloor(floor)?.Figures[elite.Id].Elite, Is.True);
                if (PartyField<FineActualCombat>(party, "Combat") is FineActualCombat fight && fight.RootBindings.Any(item => item.Binding.Elite != null) &&
                    MotionOf(party).InspectCommitted().Single(body => body.Id == elite.Id).Health > plain) healthy++;
            }
            Assert.That(healthy, Is.Positive, "It was in a fight with more health than others have.");
        }

        // Levels that no party has, and two elites: the dungeon is not saved, and the save before stays.
        [Test, Timeout(600000)]
        public void H1FineAnImpossiblePartyIsNeverSaved()
        {
            var bench = OccupiedRootBench.Build(single: true);
            bench.Saves = false;
            object party = null;
            for (int visit = 0; visit < 10 && party == null; visit++)
            {
                Assert.That(bench.Admit(), Is.True);
                if (RosterOf(OnlyParty(bench)).Members.Count >= 3) party = OnlyParty(bench); else Empty(bench);
            }
            bench.Save(); party = OnlyParty(bench);
            byte[] before = File.ReadAllBytes(bench.Path);
            var real = RosterOf(party); int count = real.Members.Count, run = RunOf(party);
            void Pretend(int[] levels, bool[] elite) => party.GetType().GetField("Roster", TimedAny).SetValue(party, ActualAdmittedRoster.FromSelection(
                RunPartyGenerator.Create(bench.Inputs.Configuration.PhaseFiveB, RunSimulationService.RunId(run)), levels, elite));
            foreach (var (what, levels, elite) in new[] {
                ("too far apart", Enumerable.Range(0, count).Select(i => i == 0 ? 9 : 1).ToArray(), new bool[count]),
                ("two elites", real.Members.Select(member => member.Level).ToArray(), Enumerable.Range(0, count).Select(i => i < 2).ToArray()) })
            {
                Pretend(levels, elite);
                Assert.Catch<Exception>(() => bench.Save(), what);
                CollectionAssert.AreEqual(before, File.ReadAllBytes(bench.Path), what);
            }
            Pretend(real.Members.Select(member => member.Level).ToArray(), real.Members.Select(member => member.Elite).ToArray());
            bench.Save();
        }
    }
}
#endif
