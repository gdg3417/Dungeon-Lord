using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    internal readonly struct CorridorTrapPermission
    {
        internal int TilesPerPotentialSlot { get; }
        internal int MaximumSlots { get; }

        internal CorridorTrapPermission(int tilesPerPotentialSlot, int maximumSlots)
        {
            if (tilesPerPotentialSlot <= 0 || maximumSlots <= 0)
                throw new ArgumentException("research.catalog.invalid");
            TilesPerPotentialSlot = tilesPerPotentialSlot;
            MaximumSlots = maximumSlots;
        }

        internal int Capacity(int physicalLength) => physicalLength <= 0 ? 0 :
            Math.Min((physicalLength - 1) / TilesPerPotentialSlot + 1, MaximumSlots);
    }

    internal sealed class ResearchProjectCatalog
    {
        internal const string Invalid = "research.catalog.invalid";
        internal const string GeneralSlotId = "research.slot.primary";
        internal const string BlueprintSlotId = "research.slot.blueprint";

        private static readonly string[] CatalogFields =
            { "formatVersion", "tilesPerPotentialTrapSlot", "initialTrapSlots", "openFamilies", "projects" };
        private static readonly string[] ProjectFields =
            { "projectId", "slotId", "timingRuleReference", "requiresCompletedRun", "prerequisiteProjectId",
                "corridorTrapCapacityTier", "requiredFamily", "unlocksOptionId", "nameKey", "descriptionKey" };

        private readonly Dictionary<string, Project> byId = new Dictionary<string, Project>(StringComparer.Ordinal);
        private readonly List<Project> capacityTiers = new List<Project>();
        private readonly Dictionary<string, string> unlocking = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly int tilesPerPotentialSlot;
        private readonly int initialSlots;
        internal IReadOnlyList<Project> Projects { get; }
        internal int UnitsPerSecond { get; }

        internal sealed class Project
        {
            internal ResearchTimingRule Timing { get; }
            internal string Id => Timing.ProjectId;
            internal string SlotId => Timing.SlotId;
            internal bool RequiresCompletedRun { get; }
            internal string PrerequisiteProjectId { get; }
            internal int CorridorTrapCapacityTier { get; }
            /// <summary>The monster family that the project needs, or empty.</summary>
            internal string RequiredFamily { get; }
            internal bool FamilyOpen { get; }
            /// <summary>What can be bought once the project is claimed, or empty.</summary>
            internal string UnlocksOptionId { get; }
            internal string NameKey { get; }
            internal string DescriptionKey { get; }

            internal Project(ResearchTimingRule timing, bool requiresCompletedRun, string prerequisite,
                int capacityTier, string family, bool familyOpen, string unlocks, string nameKey, string descriptionKey)
            {
                Timing = timing;
                RequiresCompletedRun = requiresCompletedRun;
                PrerequisiteProjectId = prerequisite;
                CorridorTrapCapacityTier = capacityTier;
                RequiredFamily = family; FamilyOpen = familyOpen; UnlocksOptionId = unlocks;
                NameKey = nameKey;
                DescriptionKey = descriptionKey;
            }

            internal bool MeetsPrerequisites(SaveData save) => save != null && FamilyOpen &&
                (!RequiresCompletedRun || RunHistoryState.HasCompletedAdventurerRun(save.runHistory)) &&
                (PrerequisiteProjectId.Length == 0 || Claimed(save.completedResearch, PrerequisiteProjectId));
        }

        internal ResearchProjectCatalog(byte[] source, ResearchTimingRules timing, SpatialSerializedInputLimits limits)
        {
            UnitsPerSecond = timing.UnitsPerSecond;
            var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
            if (!ContractJson.TryParse(source, limits, issues, out var root, allowWhitespace: true) ||
                !ContractJson.ValidateShape(root, CatalogFields, issues) ||
                !RecoveryEpisode.TryInteger(root.Fields[0].Value, out long format) || format != 1 ||
                !TryPositiveInt(root.Fields[1].Value, out tilesPerPotentialSlot) ||
                !TryPositiveInt(root.Fields[2].Value, out initialSlots) ||
                root.Fields[3].Value.Kind != ContractJsonKind.Array || root.Fields[4].Value.Kind != ContractJsonKind.Array)
                throw new ArgumentException(Invalid);
            // Both families are open until the Core milestone brings the choice between them.
            var families = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in root.Fields[3].Value.Items)
                if (!ContractJson.String(item, out string open) || string.IsNullOrWhiteSpace(open) || !families.Add(open))
                    throw new ArgumentException(Invalid);

            var projects = new List<Project>();
            foreach (var row in root.Fields[4].Value.Items)
            {
                if (!ContractJson.ValidateShape(row, ProjectFields, issues) ||
                    !Nonempty(row, 0, out string id) || byId.ContainsKey(id) ||
                    !Nonempty(row, 1, out string slot) || !IsSlot(slot) ||
                    !Nonempty(row, 2, out string pinned) || timing.Resolve(pinned, out var rule) != null ||
                    !rule.AllowsOffline || id != rule.ProjectId || slot != rule.SlotId ||
                    row.Fields[3].Value.Kind != ContractJsonKind.Boolean ||
                    !ContractJson.String(row.Fields[4].Value, out string prerequisite) ||
                    prerequisite.Length != 0 && !byId.ContainsKey(prerequisite) ||
                    !RecoveryEpisode.TryInteger(row.Fields[5].Value, out long tier) || tier > int.MaxValue - initialSlots ||
                    !ContractJson.String(row.Fields[6].Value, out string family) ||
                    !ContractJson.String(row.Fields[7].Value, out string unlocks) ||
                    unlocks.Length != 0 && (!MvpDungeonPlacements.MvpDungeonPlacementIds.IsAllowedOption(unlocks) || !unlocking.TryAdd(unlocks, id)) ||
                    !Nonempty(row, 8, out string name) || !Nonempty(row, 9, out string description))
                    throw new ArgumentException(Invalid);

                bool requiresRun = row.Fields[3].Value.Text == "true";
                if (requiresRun && prerequisite.Length != 0 || tier > 0 &&
                    (slot != GeneralSlotId || tier != capacityTiers.Count + 1 ||
                    prerequisite.Length == 0 || capacityTiers.Count != 0 &&
                    prerequisite != capacityTiers[capacityTiers.Count - 1].Id))
                    throw new ArgumentException(Invalid);

                var project = new Project(rule, requiresRun, prerequisite, (int)tier,
                    family, family.Length == 0 || families.Contains(family), unlocks, name, description);
                byId.Add(id, project);
                projects.Add(project);
                if (tier > 0)
                    capacityTiers.Add(project);
            }
            Projects = projects.AsReadOnly();
        }

        internal bool TryProject(string id, out Project project)
        {
            project = null;
            return id != null && byId.TryGetValue(id, out project);
        }

        /// <summary>The project that must be claimed before this can be bought. Null when nothing is missing.</summary>
        internal Project Missing(string optionId, CompletedResearchState completed) =>
            optionId != null && unlocking.TryGetValue(optionId, out string project) && !Claimed(completed, project) ? byId[project] : null;

        internal int CorridorTrapCapacity(int physicalLength, CompletedResearchState completed) =>
            TrapPermission(completed).Capacity(physicalLength);

        internal Project NextCorridorTrapCapacityProject(int physicalLength, CompletedResearchState completed)
        {
            int slots = MaximumCorridorTrapSlots(completed);
            int rank = slots - initialSlots;
            if (rank >= capacityTiers.Count) return null;
            int current = new CorridorTrapPermission(tilesPerPotentialSlot, slots).Capacity(physicalLength);
            int after = new CorridorTrapPermission(tilesPerPotentialSlot, slots + 1).Capacity(physicalLength);
            return after > current ? capacityTiers[rank] : null;
        }

        internal CorridorTrapPermission TrapPermission(CompletedResearchState completed) =>
            new CorridorTrapPermission(tilesPerPotentialSlot, MaximumCorridorTrapSlots(completed));

        internal int MaximumCorridorTrapSlots(CompletedResearchState completed)
        {
            int rank = 0;
            foreach (var tier in capacityTiers)
            {
                if (!Claimed(completed, tier.Id) || !Claimed(completed, tier.PrerequisiteProjectId)) break;
                rank = tier.CorridorTrapCapacityTier;
            }

            return initialSlots + rank;
        }

        internal static bool Claimed(CompletedResearchState completed, string id) =>
            !string.IsNullOrEmpty(id) && completed?.ProjectIds?.Contains(id, StringComparer.Ordinal) == true;

        internal static bool IsSlot(string slot) => slot == GeneralSlotId || slot == BlueprintSlotId;

        private static bool Nonempty(ContractJsonNode row, int field, out string value) =>
            ContractJson.String(row.Fields[field].Value, out value) && !string.IsNullOrWhiteSpace(value);

        private static bool TryPositiveInt(ContractJsonNode node, out int value)
        {
            value = 0;
            if (!RecoveryEpisode.TryInteger(node, out long exact) || exact <= 0 || exact > int.MaxValue) return false;
            value = (int)exact;
            return true;
        }
    }
}
