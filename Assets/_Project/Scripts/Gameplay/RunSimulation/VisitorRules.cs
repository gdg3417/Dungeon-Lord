using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;

namespace DungeonBuilder.M0.Gameplay.RunSimulation
{
    /// <summary>How much stronger an elite visitor is than others of its class and level. No bonus: null.</summary>
    internal sealed class EliteBonus
    {
        internal readonly int HealthPercent, PowerPercent;
        internal EliteBonus(int healthPercent, int powerPercent) { HealthPercent = healthPercent; PowerPercent = powerPercent; }
    }

    /// <summary>What adventurers say about one floor. The levels go from 0 to 20, the certainties from 0 to 1.</summary>
    internal readonly struct FloorTalk
    {
        internal readonly int Danger, Reward;
        internal readonly double DangerCertainty, RewardCertainty;
        internal FloorTalk(int danger, double dangerCertainty, int reward, double rewardCertainty)
        { Danger = danger; DangerCertainty = dangerCertainty; Reward = reward; RewardCertainty = rewardCertainty; }
    }

    /// <summary>Why a party comes (DL-GAME-037): the first floor, one floor further down, or as deep as it can.</summary>
    internal enum VisitorGoal { FirstFloor, TargetFloor, DeepestFloor }

    /// <summary>Which visitors come: the approved recruitment workbook v0.1 (DL-GAME-037) and the values W1 to W8 of the owner
    /// (2026-12-29). Everything is chosen from the fixed number of a visit, never from the random numbers of a fight.</summary>
    internal sealed class VisitorRules
    {
        [Serializable]
        internal sealed class Policy
        {
            public string RuleSourceId;
            public int MaximumLevel, RarityPercent, TopLevelLocalPercent, DiscoveryLevel, ChallengeTolerance, RiskTolerance;
            public int ChallengeWeight, RewardWeight, ShallowWeight, TargetWeight, DeepestWeight;
            public int ReachReports, MaximumReports, MaximumThings;
            public int[] CertaintyPerMille;
            public int ChangedPercent, AdvancedClassLevels, BossLevels, TrapLevels, MaximumTrapLevels, MaximumReward, MissingLevels, MissingCertaintyPercent;
            public int LevelsPerBand;
            public int[] SpreadPerBand;
            public int EliteUnknownPerMille, EliteFamousPerMille, EliteHealthPercent, ElitePowerPercent, ExpectedPercent;
        }

        // The certainty of a report is counted in these, so that comparisons are exact.
        internal const int Certain = 100000;
        internal static readonly string[] Fields = { "RuleSourceId", "MaximumLevel", "RarityPercent", "TopLevelLocalPercent", "DiscoveryLevel",
            "ChallengeTolerance", "RiskTolerance", "ChallengeWeight", "RewardWeight", "ShallowWeight", "TargetWeight", "DeepestWeight", "ReachReports",
            "MaximumReports", "MaximumThings", "CertaintyPerMille", "ChangedPercent", "AdvancedClassLevels", "BossLevels", "TrapLevels", "MaximumTrapLevels",
            "MaximumReward", "MissingLevels", "MissingCertaintyPercent", "LevelsPerBand", "SpreadPerBand", "EliteUnknownPerMille",
            "EliteFamousPerMille", "EliteHealthPercent", "ElitePowerPercent", "ExpectedPercent" };
        internal readonly Policy Values;
        internal readonly EliteBonus Elite;

        internal VisitorRules(Policy policy, int maximumLevel)
        {
            bool Within(int value, int least, int most) => value >= least && value <= most;
            if (policy == null || string.IsNullOrWhiteSpace(policy.RuleSourceId) || !Within(policy.MaximumLevel, 1, maximumLevel) ||
                !Within(policy.RarityPercent, 1, 100) || !Within(policy.TopLevelLocalPercent, 1, 100) || policy.DiscoveryLevel < 1 ||
                policy.ChallengeTolerance < 1 || policy.RiskTolerance < 1 || policy.ChallengeWeight < 1 || policy.RewardWeight < 1 ||
                policy.ChallengeWeight + policy.RewardWeight != 100 || policy.ShallowWeight < 1 || policy.TargetWeight < 1 ||
                policy.DeepestWeight < 1 || policy.ShallowWeight + policy.TargetWeight + policy.DeepestWeight != 100 ||
                policy.ReachReports < 1 || !Within(policy.MaximumReports, 1, 1000000) || !Within(policy.MaximumThings, 1, 1024) ||
                policy.CertaintyPerMille == null || !Within(policy.CertaintyPerMille.Length, 1, 10) ||
                policy.CertaintyPerMille.Where((value, i) => !Within(value, 1, 1000) || i > 0 && value <= policy.CertaintyPerMille[i - 1]).Any() ||
                !Within(policy.ChangedPercent, 1, 100) || !Within(policy.AdvancedClassLevels, 0, 20) || !Within(policy.BossLevels, 0, 20) || !Within(policy.TrapLevels, 0, 20) ||
                !Within(policy.MaximumTrapLevels, 0, 20) || !Within(policy.MaximumReward, 1, 1000) || !Within(policy.MissingLevels, 0, 20) ||
                !Within(policy.MissingCertaintyPercent, 1, 100) || policy.LevelsPerBand < 1 || policy.SpreadPerBand == null ||
                policy.SpreadPerBand.Length * policy.LevelsPerBand < policy.MaximumLevel || policy.SpreadPerBand.Any(value => !Within(value, 0, 20)) ||
                !Within(policy.EliteUnknownPerMille, 0, 1000) || !Within(policy.EliteFamousPerMille, policy.EliteUnknownPerMille, 1000) ||
                !Within(policy.EliteHealthPercent, 0, 1000) || !Within(policy.ElitePowerPercent, 0, 1000) || !Within(policy.ExpectedPercent, 1, 100))
                throw new ArgumentException(MonsterProgressionRules.Invalid);
            Values = policy;
            Elite = new EliteBonus(policy.EliteHealthPercent, policy.ElitePowerPercent);
        }

        internal int MaximumLevel => Values.MaximumLevel;

        /// <summary>How sure a report is that was given so many times, in parts of <see cref="Certain"/>.</summary>
        internal int Certainty(int confirmed, bool changed) => Values.CertaintyPerMille[confirmed - 1] * (changed ? Values.ChangedPercent : 100);

        /// <summary>How far word of the dungeon has travelled, from 0 to below 1.</summary>
        internal double Reach(int reports) => reports / (double)(reports + Values.ReachReports);

        private double Rarity(int level)
        {
            double rarity = 1;
            for (int i = 1; i < level; i++) rarity *= Values.RarityPercent / 100d;
            return rarity;
        }

        // The part of the adventurers of a level that lives near enough to come without having heard of the dungeon.
        private double Local(int level) => MaximumLevel == 1 ? 1 :
            1 + (Values.TopLevelLocalPercent / 100d - 1) * (level - 1) / (MaximumLevel - 1);

        internal double Weight(int level, FloorTalk floor, double approach, double reach, double prior)
        {
            double beyond = Math.Max(0, level - Values.DiscoveryLevel), unknown = 1 / (1 + beyond * beyond);
            double challenge = 1 / (1 + Math.Abs(level - floor.Danger) / (double)Values.ChallengeTolerance);
            double reward = Math.Min(1, floor.Reward / (double)level);
            double risk = Math.Max(0, 1 - Math.Max(0, Math.Max(floor.Danger * floor.DangerCertainty, approach) - level) / Values.RiskTolerance);
            double suitable = risk * (Values.ChallengeWeight / 100d * (floor.DangerCertainty * challenge + (1 - floor.DangerCertainty) * unknown) +
                Values.RewardWeight / 100d * (floor.RewardCertainty * reward + (1 - floor.RewardCertainty) * unknown));
            double local = Local(level);
            return Rarity(level) * (local + (1 - local) * reach * suitable) * prior * suitable;
        }

        /// <summary>The goals that a party can have with so many open floors. Every floor below the first is a target, all equally often.
        /// With one open floor there is none.</summary>
        internal IReadOnlyList<(VisitorGoal Goal, int Floor, double Prior)> Goals(int openFloors) =>
            new[] { (VisitorGoal.FirstFloor, 0, Values.ShallowWeight / 100d) }
                .Concat(Enumerable.Range(1, openFloors - 1).Select(floor => (VisitorGoal.TargetFloor, floor, Values.TargetWeight / 100d / (openFloors - 1))))
                .Append((VisitorGoal.DeepestFloor, openFloors - 1, Values.DeepestWeight / 100d)).ToArray();

        // How much each goal counts for each level: the goals in their order, and for each one level 1 first.
        private double[][] Weights(IReadOnlyList<FloorTalk> floors, int reports)
        {
            if (floors.Count == 0) throw new ArgumentException(MonsterProgressionRules.Invalid);
            double reach = Reach(reports);
            return Goals(floors.Count).Select(goal =>
            {
                // The way to a floor leads through all floors before it.
                double approach = floors.Take(goal.Floor).Select(item => item.Danger * item.DangerCertainty).DefaultIfEmpty(0).Max();
                return Enumerable.Range(1, MaximumLevel).Select(level => Weight(level, floors[goal.Floor], approach, reach, goal.Prior)).ToArray();
            }).ToArray();
        }

        /// <summary>How likely each goal is for a visitor of this level, in the order of <see cref="Goals"/>. Together they are 1.</summary>
        internal double[] GoalShares(int level, IReadOnlyList<FloorTalk> floors, int reports)
        {
            var weights = Weights(floors, reports).Select(goal => goal[level - 1]).ToArray();
            double total = weights.Sum();
            if (!(total > 0)) throw new InvalidOperationException(MonsterProgressionRules.Invalid);
            return weights.Select(weight => weight / total).ToArray();
        }

        /// <summary>How likely each level is, level 1 first. Together they are 1. The floors are the open ones, the first one first.</summary>
        internal double[] Shares(IReadOnlyList<FloorTalk> floors, int reports)
        {
            var goals = Weights(floors, reports);
            var weights = Enumerable.Range(0, MaximumLevel).Select(level => goals.Sum(goal => goal[level])).ToArray();
            double total = weights.Sum();
            // No danger sounds higher than the highest level, so somebody always comes.
            if (!(total > 0)) throw new InvalidOperationException(MonsterProgressionRules.Invalid);
            return weights.Select(weight => weight / total).ToArray();
        }

        /// <summary>The shortest range of levels that most visitors will come from. Of two equally short ones the more likely one.</summary>
        internal (int Lowest, int Highest) Expected(double[] shares)
        {
            for (int length = 1; length < shares.Length; length++)
            {
                var (share, lowest) = Enumerable.Range(1, shares.Length - length + 1).Select(low => (shares.Skip(low - 1).Take(length).Sum(), low))
                    .OrderByDescending(item => item.Item1).ThenBy(item => item.low).First();
                if (share * 100 >= Values.ExpectedPercent) return (lowest, lowest + length - 1);
            }
            return (1, shares.Length);
        }

        private int Spread(int level) => Values.SpreadPerBand[(level - 1) / Values.LevelsPerBand];

        // The levels that the others may have beside one of this level. An odd spread reaches further on one side.
        internal (int Lowest, int Highest) Window(int level, bool upward)
        {
            int spread = Spread(level), odd = spread % 2;
            return (Math.Max(1, level - spread / 2 - (upward ? 0 : odd)), Math.Min(MaximumLevel, level + spread / 2 + (upward ? odd : 0)));
        }

        /// <summary>Whether a party can have these levels. Which member it was built around is not known afterwards, so one possible
        /// member is enough.</summary>
        internal bool MayBeTogether(IReadOnlyCollection<int> levels) => levels.All(level => level >= 1 && level <= MaximumLevel) &&
            levels.Any(level => new[] { false, true }.Any(upward => Window(level, upward) is var (low, high) && levels.All(other => other >= low && other <= high)));

        /// <summary>How likely each level is for another member, level 1 first.</summary>
        internal double[] CompanionShares(int level, bool upward, double reach)
        {
            var (low, high) = Window(level, upward);
            var weights = Enumerable.Range(1, MaximumLevel).Select(other => other < low || other > high ? 0 :
                Rarity(other) * (Local(other) + (1 - Local(other)) * reach) / (1 + Math.Abs(other - level))).ToArray();
            double total = weights.Sum();
            return weights.Select(weight => weight / total).ToArray();
        }

        /// <summary>The levels of a party, who is elite, and why it comes. First the level of one member is chosen, then the goal that
        /// such a visitor has. The same visit to the same dungeon always gives the same.</summary>
        internal (int[] Levels, bool[] Elite, VisitorGoal Goal, int Floor) Choose(string runId, int members, IReadOnlyList<FloorTalk> floors, int reports)
        {
            uint Word(string purpose, int ordinal) => RunPartyGenerator.IdentityWord(Values.RuleSourceId, runId, purpose, ordinal);
            int level = 1 + RunPartyGenerator.Select(Shares(floors, reports), Word("level", 0));
            int chosen = (int)(Word("reference", 0) % (uint)members);
            double reach = Reach(reports);
            var others = CompanionShares(level, Word("side", 0) % 2 == 1, reach);
            var levels = Enumerable.Range(0, members).Select(i => i == chosen ? level : 1 + RunPartyGenerator.Select(others, Word("companion", i))).ToArray();
            double elite = (Values.EliteUnknownPerMille + (Values.EliteFamousPerMille - Values.EliteUnknownPerMille) * reach) / 1000;
            int star = Word("elite", 0) / 4294967296d < elite ? (int)(Word("elite.member", 0) % (uint)members) : -1;
            var goal = Goals(floors.Count)[RunPartyGenerator.Select(GoalShares(level, floors, reports), Word("goal", 0))];
            return (levels, Enumerable.Range(0, members).Select(i => i == star).ToArray(), goal.Goal, goal.Floor);
        }
    }
}
