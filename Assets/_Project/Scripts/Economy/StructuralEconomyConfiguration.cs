using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine;

namespace DungeonBuilder.M0.Economy
{
    [Serializable]
    public sealed class StructuralPrice
    {
        public string DefinitionId;
        public double Mana;
    }

    /// <summary>What the Core holds and earns once this research is claimed. The first level needs none.</summary>
    [Serializable]
    public sealed class CoreLevelRow
    {
        public string ResearchId;
        public double ManaCapacity;
        public double ManaPerMinute;
    }

    [Serializable]
    public sealed class StructuralEconomyConfiguration
    {
        public StructuralPrice[] Rooms;
        public StructuralPrice[] Corridors;
        public double MovementFactor;
        public double ReplacementFactor;
        public double RefundPercentage;
        public CoreLevelRow[] CoreLevels;
        public double UndoSeconds;
    }

    /// <summary>Immutable price/cap authority, separate from geometry and frozen migration inputs. It is read at one Core
    /// level. The loaded one stands at level 1, and <see cref="At"/> gives the one of a dungeon.</summary>
    public sealed class StructuralEconomySnapshot
    {
        private readonly Dictionary<string, double> rooms;
        private readonly Dictionary<string, double> corridors;
        private readonly StructuralEconomySnapshot[] levels;
        private StructuralEconomySnapshot(StructuralEconomySnapshot first, StructuralEconomySnapshot[] all, int level, CoreLevelRow row)
        {
            rooms = first.rooms; corridors = first.corridors; levels = all;
            MovementFactor = first.MovementFactor; ReplacementFactor = first.ReplacementFactor;
            RefundPercentage = first.RefundPercentage; UndoSeconds = first.UndoSeconds;
            CoreLevel = level; CoreResearchId = row.ResearchId; ManaCapacity = row.ManaCapacity; CoreManaPerMinute = row.ManaPerMinute;
        }
        private StructuralEconomySnapshot(StructuralEconomyConfiguration config)
        {
            rooms = config.Rooms.OrderBy(p => p.DefinitionId, StringComparer.Ordinal)
                .ToDictionary(p => p.DefinitionId, p => p.Mana, StringComparer.Ordinal);
            corridors = config.Corridors.OrderBy(p => p.DefinitionId, StringComparer.Ordinal)
                .ToDictionary(p => p.DefinitionId, p => p.Mana, StringComparer.Ordinal);
            MovementFactor = config.MovementFactor; ReplacementFactor = config.ReplacementFactor;
            RefundPercentage = config.RefundPercentage; UndoSeconds = config.UndoSeconds;
            CoreLevel = 1; CoreResearchId = string.Empty;
            ManaCapacity = config.CoreLevels[0].ManaCapacity; CoreManaPerMinute = config.CoreLevels[0].ManaPerMinute;
            levels = new StructuralEconomySnapshot[config.CoreLevels.Length];
            levels[0] = this;
            for (int index = 1; index < levels.Length; index++)
                levels[index] = new StructuralEconomySnapshot(this, levels, index + 1, config.CoreLevels[index]);
        }
        public double MovementFactor { get; }
        public double ReplacementFactor { get; }
        public double RefundPercentage { get; }
        public int CoreLevel { get; }
        public string CoreResearchId { get; }
        public double ManaCapacity { get; }
        public double CoreManaPerMinute { get; }
        public double UndoSeconds { get; }
        internal IReadOnlyList<StructuralEconomySnapshot> CoreLevels => levels;
        /// <summary>The most that the Core can ever hold.</summary>
        internal double FinalManaCapacity => levels[levels.Length - 1].ManaCapacity;
        /// <summary>The prices and the Core of a dungeon with this claimed research. A level counts only together with every one before it.</summary>
        internal StructuralEconomySnapshot At(CompletedResearchState completed)
        {
            int level = 1;
            while (level < levels.Length && ResearchProjectCatalog.Claimed(completed, levels[level].CoreResearchId)) level++;
            return levels[level - 1];
        }
        public bool TryRoom(string id, out double price) => rooms.TryGetValue(id ?? string.Empty, out price);
        public bool TryCorridor(string id, out double price) => corridors.TryGetValue(id ?? string.Empty, out price);
        public static bool Nonnegative(double value) => !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0;

        public static bool TryCreate(StructuralEconomyConfiguration config, SpatialContentCatalog catalog,
            out StructuralEconomySnapshot result)
        {
            result = null;
            if (config == null || catalog?.Rooms == null || catalog.Corridors == null ||
                !PricesValid(config.Rooms, catalog.Rooms.Select(r => r.RoomDefinitionId)) ||
                !PricesValid(config.Corridors, catalog.Corridors.Select(c => c.CorridorDefinitionId)) ||
                !Nonnegative(config.MovementFactor) || config.MovementFactor > 1 ||
                !Nonnegative(config.ReplacementFactor) || config.ReplacementFactor > 1 ||
                !Nonnegative(config.RefundPercentage) || config.RefundPercentage > 1 ||
                !CoreLevelsValid(config.CoreLevels) ||
                !Nonnegative(config.UndoSeconds) || config.UndoSeconds == 0) return false;
            result = new StructuralEconomySnapshot(config); return true;
        }

        public static bool TryParse(byte[] bytes, SpatialContentCatalog catalog,
            CanonicalSpatialSerializationLimits limits, out StructuralEconomySnapshot result)
        {
            result = null;
            try
            {
                var issues = new SpatialIssueCollector(limits.Serialized.MaximumDiagnostics);
                if (!ContractJson.TryParse(bytes, limits.Serialized, issues, out ContractJsonNode root, allowWhitespace: true) ||
                    !Members(root, "Rooms", "Corridors", "MovementFactor", "ReplacementFactor",
                        "RefundPercentage", "CoreLevels", "UndoSeconds")) return false;
                foreach (ContractJsonNode list in root.Fields.Take(2).Select(f => f.Value))
                    if (list.Kind != ContractJsonKind.Array || list.Items.Any(p => !Members(p, "DefinitionId", "Mana") ||
                        p.Fields[0].Value.Kind != ContractJsonKind.String || p.Fields[1].Value.Kind != ContractJsonKind.Number))
                        return false;
                var core = root.Fields[5].Value;
                if (core.Kind != ContractJsonKind.Array || core.Items.Any(row => !Members(row, "ResearchId", "ManaCapacity", "ManaPerMinute") ||
                    row.Fields[0].Value.Kind != ContractJsonKind.String || row.Fields.Skip(1).Any(f => f.Value.Kind != ContractJsonKind.Number)) ||
                    root.Fields.Where((_, index) => index > 1 && index != 5).Any(f => f.Value.Kind != ContractJsonKind.Number)) return false;
                return TryCreate(JsonUtility.FromJson<StructuralEconomyConfiguration>(
                    new UTF8Encoding(false, true).GetString(bytes)), catalog, out result);
            }
            catch { return false; }
        }
        private static bool Members(ContractJsonNode node, params string[] names) =>
            node?.Kind == ContractJsonKind.Object && node.Fields.Select(f => f.Key).SequenceEqual(names);
        private static bool PricesValid(StructuralPrice[] prices, IEnumerable<string> required)
        {
            if (prices == null || prices.Any(p => p == null || string.IsNullOrWhiteSpace(p.DefinitionId) ||
                !Nonnegative(p.Mana)) || prices.GroupBy(p => p.DefinitionId, StringComparer.Ordinal).Any(g => g.Count() != 1))
                return false;
            return prices.Select(p => p.DefinitionId).OrderBy(id => id, StringComparer.Ordinal)
                .SequenceEqual(required.OrderBy(id => id, StringComparer.Ordinal));
        }
        // The first level needs no research, every other one its own, and no level holds or earns less than the one before it.
        private static bool CoreLevelsValid(CoreLevelRow[] rows) => rows?.Length > 0 && rows.All(row => row != null &&
                Nonnegative(row.ManaCapacity) && row.ManaCapacity > 0 && Nonnegative(row.ManaPerMinute)) &&
            string.IsNullOrEmpty(rows[0].ResearchId) && rows.Skip(1).All(row => !string.IsNullOrWhiteSpace(row.ResearchId)) &&
            rows.Select(row => row.ResearchId ?? string.Empty).Distinct(StringComparer.Ordinal).Count() == rows.Length &&
            rows.Skip(1).Zip(rows, (next, before) => next.ManaCapacity >= before.ManaCapacity && next.ManaPerMinute >= before.ManaPerMinute).All(rises => rises);
        /// <summary>A purse that is over the limit stays as it is.</summary>
        public double AddWithinCapacity(double balance, double addition) =>
            balance + Math.Min(addition, Math.Max(0, ManaCapacity - balance));
    }
}
