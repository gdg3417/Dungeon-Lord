#if UNITY_EDITOR
using System;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // A player can always get out of a shortage. A permanent dead end blocks the merge (owner decision 2026-11-30). Each test
    // starts from the shortage, finds the hint on what to do, does only that, and ends with a dungeon that plays on.
    public partial class H1F4RecoveryIntegrationTests
    {
        const string NoManaHint = "ui.native.mana.healing", NobodyHint = "ui.native.visitors.not_worth_it";
        const double HighestHeat = 49; // The rules never go above it. The test below checks that.

        static SaveData RuntimeNow(OccupiedRootBench bench) => OccupiedRootBench.RuntimeOf(bench.Dungeon.Core);
        static long NextVisitIn(OccupiedRootBench bench) => FineDetachedForeground.NativeOpportunityInterval(RuntimeNow(bench), bench.Context);
        static double Kept(OccupiedRootBench bench) => MonsterContinuity.RequiredReserve(RuntimeNow(bench).validatedCanonicalSpatialState,
            bench.Context.MonsterRecovery, bench.Dungeon.Core.NativeContinuity);
        static double PriceOf(OccupiedRootBench bench, string option)
        {
            Assert.That(bench.Acquisition.TryPrice(LootCategory, option, out double price), Is.True);
            return price;
        }

        // Plays until something is true, in dungeon time. Returns the seconds it took.
        static int PlayUntil(OccupiedRootBench bench, Func<bool> done, int minutes, string what)
        {
            for (int second = 0; second < minutes * 60; second++)
            {
                if (done()) return second;
                bench.Observe();
            }
            Assert.Fail($"Not within {minutes} minutes: {what}. Mana {WalletOf(bench):0.0}, kept {Kept(bench):0.0}, Heat {RuntimeNow(bench).structureRuntime.Heat:0.0}, " +
                $"next visit {NextVisitIn(bench)}, hint {bench.Dungeon.Core.WhyNobodyComes() ?? "none"}");
            return 0;
        }

        static void SomebodyComes(OccupiedRootBench bench, string why)
        {
            int visits = RuntimeNow(bench).runHistory.NextRunSequence;
            int waited = PlayUntil(bench, () => RuntimeNow(bench).runHistory.NextRunSequence > visits, 5, "a visit " + why);
            TestContext.WriteLine($"A visit {why} after {waited} s, mana {WalletOf(bench):0.0}");
        }

        // The last visit went as badly as it can: the largest party died, and the Heat is at its highest.
        static void WorstVisit(OccupiedRootBench bench, double mana)
        {
            RuntimeNow(bench).structureRuntime.ManaReserve = 100; // The bench can hold more than the store allows.
            Assert.That(bench.Admit(), Is.True);
            Empty(bench);
            var runtime = RuntimeNow(bench);
            var last = runtime.runHistory.LatestOutcome;
            last.Success = false;
            last.SurvivalSummary.DeathCount = last.SurvivalSummary.PartySize = bench.Inputs.Configuration.MaxPartySize;
            last.SurvivalSummary.SurvivorCount = 0;
            runtime.structureRuntime.Heat = HighestHeat;
            StateOf(bench).GetType().GetField("NextOpportunity", TimedAny).SetValue(StateOf(bench), null);
            runtime.structureRuntime.ManaReserve = mana;
        }

        [Test, Timeout(840000)]
        public void H1FineADungeonWithoutManaRecovers()
        {
            var bench = OccupiedRootBench.Build(single: true);
            bench.Saves = false;
            Spend(bench, 5000);
            string room = FirstRoom(bench);
            Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Goblin, 5, 11), Purchase(room, MonsterCategory, Skeleton, 11, 11),
                Purchase(room, TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId, 6, 6),
                Purchase(room, LootCategory, MvpDungeonPlacementIds.BasicLootNodeOptionId, 16, 16)));
            RuntimeNow(bench).structureRuntime.ManaReserve = 0;
            // Visitors keep coming and healing takes everything: the shortage is real, and the screen says what to do.
            for (int second = 0; second < 600; second++) bench.Observe();
            PlayUntil(bench, () => bench.Dungeon.Core.KeepsAllManaForHealing(), 5, "the hint");
            Assert.That(WalletOf(bench), Is.LessThan(PriceOf(bench, Hoard)));

            // What the hint says: the monsters go to storage, and that costs nothing.
            string[] monsters = { At(bench, bench.First, 5, 11), At(bench, bench.First, 11, 11) };
            double before = WalletOf(bench);
            Change(bench, Store(bench, bench.First, monsters));
            Assert.That(WalletOf(bench), Is.EqualTo(before));
            Assert.That(bench.Dungeon.Core.KeepsAllManaForHealing(), Is.False);
            Empty(bench);
            int waited = PlayUntil(bench, () => WalletOf(bench) >= 40, 30, "enough mana to go on");
            TestContext.WriteLine($"{before:0.0} to {WalletOf(bench):0.0} mana in {waited} s");

            // The dungeon plays on with one of the monsters.
            Change(bench, Back(bench, bench.First, monsters[0], room, 5, 11));
            Assert.That(bench.Dungeon.Core.KeepsAllManaForHealing(), Is.False);
            SomebodyComes(bench, "with the monster back");
        }

        // With mana for better loot, and with an empty store at the same time. Then the mana has to come back by itself first.
        [Test, Timeout(840000)]
        public void H1FineADungeonWithoutVisitorsGetsThemBack([Values(100, 0)] int mana, [Values(false, true)] bool goblin)
        {
            var bench = OccupiedRootBench.Build(single: true);
            bench.Saves = false;
            Spend(bench, 5000);
            string room = FirstRoom(bench);
            Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, goblin ? Goblin : Skeleton, 5, 11), Purchase(room, LootCategory, Cache, 16, 16)));
            WorstVisit(bench, mana);
            Assert.That(NextVisitIn(bench), Is.Zero, "Nobody wants to come.");
            Assert.That(bench.Dungeon.Core.WhyNobodyComes(), Is.EqualTo(NobodyHint));
            Assert.That(bench.Dungeon.Core.KeepsAllManaForHealing(), Is.EqualTo(mana == 0));
            int visits = RuntimeNow(bench).runHistory.NextRunSequence;
            for (int second = 0; second < 300; second++) bench.Observe();
            Assert.That(RuntimeNow(bench).runHistory.NextRunSequence, Is.EqualTo(visits), "It does not end by itself.");
            Assert.That(bench.Dungeon.Core.WhyNobodyComes(), Is.EqualTo(NobodyHint));

            // What the hint says: mana builds up while nobody comes, and better loot attracts visitors.
            double price = PriceOf(bench, Hoard);
            int waited = PlayUntil(bench, () => WalletOf(bench) - Kept(bench) >= price, 30, "enough mana for better loot");
            TestContext.WriteLine($"{waited + 300} s until there was mana for better loot");
            // The room has no space for more loot, so the small one is replaced, as "Replace" in the editor does.
            var better = Store(bench, bench.First, At(bench, bench.First, 16, 16));
            better.Purchases = new[] { Purchase(room, LootCategory, Hoard, 16, 5) };
            Change(bench, better);
            Assert.That(bench.Dungeon.Core.WhyNobodyComes(), Is.Null);
            SomebodyComes(bench, "with better loot");
        }

        // The rule behind it: whatever happened in the last visit, one Glittering Hoard with any monster brings somebody. A
        // later change of the balance that breaks this fails here.
        [Test, Timeout(600000)]
        public void H1FineBetterLootAlwaysBringsVisitorsBack()
        {
            var policy = OccupiedRootBench.Build(single: true).Inputs.Configuration;
            Assert.That(policy.HeatConcernMaximum, Is.EqualTo(HighestHeat), "The highest Heat");
            foreach (string monster in policy.MvpPlacementEffects.Where(effect => effect.CategoryId == MonsterCategory).Select(effect => effect.OptionId))
            {
                // The Zombie can only be bought after its research.
                var bench = OccupiedRootBench.Build(single: true, learned: ZombieProject);
                bench.Saves = false;
                Spend(bench, 5000);
                string room = FirstRoom(bench);
                Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, monster, 5, 11), Purchase(room, LootCategory, Hoard, 16, 5)));
                WorstVisit(bench, 100);
                for (int deaths = 0; deaths <= policy.MaxPartySize; deaths++)
                    foreach (double heat in new[] { 0, policy.HeatNoticeMinimum, policy.HeatConcernMinimum, policy.HeatConcernMaximum })
                    {
                        RuntimeNow(bench).runHistory.LatestOutcome.SurvivalSummary.DeathCount = deaths;
                        RuntimeNow(bench).structureRuntime.Heat = heat;
                        Assert.That(NextVisitIn(bench), Is.GreaterThan(0), $"{monster}, {deaths} deaths, Heat {heat}");
                    }
            }
        }
    }
}
#endif
