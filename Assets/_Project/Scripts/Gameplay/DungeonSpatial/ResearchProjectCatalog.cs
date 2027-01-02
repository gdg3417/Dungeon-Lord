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

    /// <summary>What research changes for the healing of monsters and the repair of traps. The default changes nothing.</summary>
    internal readonly struct RestorationTerms
    {
        /// <summary>Monsters that survived a visit heal to full health too, with mana that is not held back.</summary>
        internal readonly bool HealsFully;
        internal readonly int HealingDiscountPercent, TrapDiscountPercent;
        internal RestorationTerms(bool healsFully, int healing, int traps)
        { HealsFully = healsFully; HealingDiscountPercent = healing; TrapDiscountPercent = traps; }
        /// <summary>The exact price, without rounding to whole mana.</summary>
        internal static double Cost(long mana, int discountPercent) => discountPercent == 0 ? mana : mana * (100L - discountPercent) / 100d;
    }

    internal sealed class ResearchProjectCatalog
    {
        internal const string Invalid = "research.catalog.invalid";
        internal const string GeneralSlotId = "research.slot.primary";
        internal const string BlueprintSlotId = "research.slot.blueprint";

        private static readonly string[] CatalogFields =
            { "formatVersion", "tilesPerPotentialTrapSlot", "initialTrapSlots", "initialMonsterLevel", "openFamilies", "projects" };
        private static readonly string[] ProjectFields =
            { "projectId", "slotId", "timingRuleReference", "requiresCompletedRun", "prerequisiteProjectId", "anyOfProjectIds", "anyOfCount",
                "corridorTrapCapacityTier", "monsterLevelLimit", "monsterLevelStep", "requiredFamily", "unlocksOptionId", "nameKey", "descriptionKey",
                "healsFully", "healingDiscountPercent", "trapRepairDiscountPercent", "builtFloor", "openFloor" };

        private readonly Dictionary<string, Project> byId = new Dictionary<string, Project>(StringComparer.Ordinal);
        private readonly List<Project> capacityTiers = new List<Project>();
        private readonly List<Project> levelTiers = new List<Project>();
        private readonly List<Project> healingTiers = new List<Project>(), trapTiers = new List<Project>();
        private readonly Dictionary<string, string> unlocking = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly int tilesPerPotentialSlot;
        private readonly int initialSlots, initialLevel;
        internal IReadOnlyList<Project> Projects { get; }
        internal int UnitsPerSecond { get; }

        internal sealed class Project
        {
            internal ResearchTimingRule Timing { get; }
            internal string Id => Timing.ProjectId;
            internal string SlotId => Timing.SlotId;
            internal bool RequiresCompletedRun { get; }
            internal string PrerequisiteProjectId { get; }
            /// <summary>So many different projects of these have to be claimed first. Empty when there is no such rule.</summary>
            internal IReadOnlyList<string> AnyOfProjectIds { get; }
            internal int AnyOfCount { get; }
            internal int CorridorTrapCapacityTier { get; }
            /// <summary>The level that monsters can reach once the project is claimed, or zero.</summary>
            internal int MonsterLevelLimit { get; }
            /// <summary>How many levels can be bought at once from then on, or zero.</summary>
            internal int MonsterLevelStep { get; }
            /// <summary>What the monsters have to do before the project can start, or null.</summary>
            internal (string Id, int Needed)? Goal { get; }
            /// <summary>The monster family that the project needs, or empty.</summary>
            internal string RequiredFamily { get; }
            internal bool FamilyOpen { get; }
            /// <summary>The item that can be bought, or the class that a monster can take, once the project is claimed. Or empty.</summary>
            internal string UnlocksOptionId { get; }
            internal bool HealsFully { get; }
            /// <summary>How much cheaper healing and trap repair are in all once the project is claimed, or zero.</summary>
            internal int HealingDiscountPercent { get; }
            internal int TrapDiscountPercent { get; }
            /// <summary>The floor that has to be built before the project can start, open or closed. Or zero.</summary>
            internal int BuiltFloor { get; }
            /// <summary>The floor that has to be built and open before the project can start. Or zero.</summary>
            internal int OpenFloor { get; }
            internal string NameKey { get; }
            internal string DescriptionKey { get; }

            internal Project(ResearchTimingRule timing, bool requiresCompletedRun, string prerequisite, string[] anyOf, int anyOfCount,
                int capacityTier, int levelLimit, int levelStep, (string, int)? goal, string family, bool familyOpen, string unlocks, string nameKey, string descriptionKey,
                bool healsFully, int healingDiscount, int trapDiscount, int builtFloor, int openFloor)
            {
                Timing = timing;
                RequiresCompletedRun = requiresCompletedRun;
                PrerequisiteProjectId = prerequisite; AnyOfProjectIds = anyOf; AnyOfCount = anyOfCount;
                CorridorTrapCapacityTier = capacityTier;
                MonsterLevelLimit = levelLimit; MonsterLevelStep = levelStep; Goal = goal;
                RequiredFamily = family; FamilyOpen = familyOpen; UnlocksOptionId = unlocks;
                HealsFully = healsFully; HealingDiscountPercent = healingDiscount; TrapDiscountPercent = trapDiscount;
                BuiltFloor = builtFloor; OpenFloor = openFloor;
                NameKey = nameKey;
                DescriptionKey = descriptionKey;
            }

            internal int GoalCount(SaveData save) =>
                save?.monsterContinuity?.Achievements?.SingleOrDefault(item => item.Id == Goal?.Id).Count ?? 0;

            internal bool HasFloors(SaveData save) =>
                (BuiltFloor == 0 || save?.spatialFloors?.Any(floor => floor?.FloorIndex == BuiltFloor - 1) == true) &&
                (OpenFloor == 0 || save?.spatialFloors?.Any(floor => floor?.FloorIndex == OpenFloor - 1 &&
                    floor.ActivationState == FloorActivationState.Active) == true);

            internal bool MeetsPrerequisites(SaveData save) => save != null && FamilyOpen && HasFloors(save) && (Goal == null || GoalCount(save) >= Goal.Value.Needed) &&
                (!RequiresCompletedRun || RunHistoryState.HasCompletedAdventurerRun(save.runHistory)) &&
                (PrerequisiteProjectId.Length == 0 || Claimed(save.completedResearch, PrerequisiteProjectId)) &&
                AnyOfProjectIds.Count(id => Claimed(save.completedResearch, id)) >= AnyOfCount;
        }

        internal ResearchProjectCatalog(byte[] source, ResearchTimingRules timing, SpatialSerializedInputLimits limits,
            MonsterProgressionRules progression = null)
        {
            UnitsPerSecond = timing.UnitsPerSecond;
            var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
            if (!ContractJson.TryParse(source, limits, issues, out var root, allowWhitespace: true) ||
                !ContractJson.ValidateShape(root, CatalogFields, issues) ||
                !RecoveryEpisode.TryInteger(root.Fields[0].Value, out long format) || format != 4 ||
                !TryPositiveInt(root.Fields[1].Value, out tilesPerPotentialSlot) ||
                !TryPositiveInt(root.Fields[2].Value, out initialSlots) ||
                !TryPositiveInt(root.Fields[3].Value, out initialLevel) ||
                root.Fields[4].Value.Kind != ContractJsonKind.Array || root.Fields[5].Value.Kind != ContractJsonKind.Array)
                throw new ArgumentException(Invalid);
            // Both families are open until the Core milestone brings the choice between them.
            var families = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in root.Fields[4].Value.Items)
                if (!ContractJson.String(item, out string open) || string.IsNullOrWhiteSpace(open) || !families.Add(open))
                    throw new ArgumentException(Invalid);

            var projects = new List<Project>();
            foreach (var row in root.Fields[5].Value.Items)
            {
                if (!ContractJson.ValidateShape(row, ProjectFields, issues) ||
                    !Nonempty(row, 0, out string id) || byId.ContainsKey(id) ||
                    !Nonempty(row, 1, out string slot) || !IsSlot(slot) ||
                    !Nonempty(row, 2, out string pinned) || timing.Resolve(pinned, out var rule) != null ||
                    !rule.AllowsOffline || id != rule.ProjectId || slot != rule.SlotId ||
                    row.Fields[3].Value.Kind != ContractJsonKind.Boolean ||
                    !ContractJson.String(row.Fields[4].Value, out string prerequisite) ||
                    prerequisite.Length != 0 && !byId.ContainsKey(prerequisite) ||
                    row.Fields[5].Value.Kind != ContractJsonKind.Array || !ContractJson.Int(row.Fields[6].Value, out int anyOfCount) ||
                    !RecoveryEpisode.TryInteger(row.Fields[7].Value, out long tier) || tier > int.MaxValue - initialSlots ||
                    !ContractJson.Int(row.Fields[8].Value, out int levelLimit) || !ContractJson.Int(row.Fields[9].Value, out int levelStep) ||
                    levelLimit < 0 || levelStep < 0 || levelStep > 0 && levelLimit == 0 ||
                    !ContractJson.String(row.Fields[10].Value, out string family) ||
                    !ContractJson.String(row.Fields[11].Value, out string unlocks) ||
                    unlocks.Length != 0 && !unlocking.TryAdd(unlocks, id) ||
                    !Nonempty(row, 12, out string name) || !Nonempty(row, 13, out string description) ||
                    row.Fields[14].Value.Kind != ContractJsonKind.Boolean ||
                    !ContractJson.Int(row.Fields[15].Value, out int healing) || !ContractJson.Int(row.Fields[16].Value, out int repair) ||
                    healing < 0 || healing >= 100 || repair < 0 || repair >= 100 ||
                    !ContractJson.Int(row.Fields[17].Value, out int built) || !ContractJson.Int(row.Fields[18].Value, out int opened) || built < 0 || opened < 0)
                    throw new ArgumentException(Invalid);

                // Different projects that stand before this one, and a number of them that can be reached.
                var anyOf = row.Fields[5].Value.Items.Select(item => ContractJson.String(item, out string other) ? other : null).ToArray();
                if (anyOf.Any(other => other == null || !byId.ContainsKey(other)) || anyOf.Distinct(StringComparer.Ordinal).Count() != anyOf.Length ||
                    anyOfCount < 0 || anyOfCount > anyOf.Length || anyOfCount == 0 != (anyOf.Length == 0) ||
                    anyOf.Length != 0 && (tier > 0 || levelLimit > 0 || healing > 0 || repair > 0)) throw new ArgumentException(Invalid);

                bool requiresRun = row.Fields[3].Value.Text == "true";
                if (requiresRun && prerequisite.Length != 0 || tier > 0 &&
                    (slot != GeneralSlotId || tier != capacityTiers.Count + 1 ||
                    prerequisite.Length == 0 || capacityTiers.Count != 0 &&
                    prerequisite != capacityTiers[capacityTiers.Count - 1].Id))
                    throw new ArgumentException(Invalid);
                // Each limit is higher than the one before it and needs its research.
                if (levelLimit > 0 && (prerequisite.Length == 0 || levelLimit <= (levelTiers.Count == 0 ? initialLevel : levelTiers[levelTiers.Count - 1].MonsterLevelLimit) ||
                    levelTiers.Count != 0 && prerequisite != levelTiers[levelTiers.Count - 1].Id)) throw new ArgumentException(Invalid);
                // A higher rank replaces the one before it and needs its research.
                bool Follows(List<Project> tiers, int discount, Func<Project, int> of) => discount == 0 || prerequisite.Length != 0 &&
                    (tiers.Count == 0 || discount > of(tiers[tiers.Count - 1]) && prerequisite == tiers[tiers.Count - 1].Id);
                if (!Follows(healingTiers, healing, item => item.HealingDiscountPercent) || !Follows(trapTiers, repair, item => item.TrapDiscountPercent))
                    throw new ArgumentException(Invalid);
                // The achievements say which class they open.
                var goal = unlocks.Length == 0 || progression == null ? null : progression.Achievements.Where(item => item.Opens == unlocks)
                    .Select(item => ((string, int)?)(item.Id, item.Needed)).SingleOrDefault();

                var project = new Project(rule, requiresRun, prerequisite, anyOf, anyOfCount, (int)tier, levelLimit, levelStep, goal,
                    family, family.Length == 0 || families.Contains(family), unlocks, name, description,
                    row.Fields[14].Value.Text == "true", healing, repair, built, opened);
                byId.Add(id, project);
                projects.Add(project);
                if (tier > 0)
                    capacityTiers.Add(project);
                if (levelLimit > 0) levelTiers.Add(project);
                if (healing > 0) healingTiers.Add(project);
                if (repair > 0) trapTiers.Add(project);
            }
            Projects = projects.AsReadOnly();
        }

        internal bool TryProject(string id, out Project project)
        {
            project = null;
            return id != null && byId.TryGetValue(id, out project);
        }

        /// <summary>The project that must be claimed before this item or class can be bought. Null when nothing is missing.</summary>
        internal Project Missing(string optionId, CompletedResearchState completed) =>
            optionId != null && unlocking.TryGetValue(optionId, out string project) && !Claimed(completed, project) ? byId[project] : null;

        private IEnumerable<Project> ClaimedLevelTiers(CompletedResearchState completed) => levelTiers.TakeWhile(tier => Claimed(completed, tier.Id));

        /// <summary>The highest level that monsters can reach and be hired at now.</summary>
        internal int MonsterLevelLimit(CompletedResearchState completed) =>
            ClaimedLevelTiers(completed).Select(tier => tier.MonsterLevelLimit).DefaultIfEmpty(initialLevel).Last();
        internal int FinalMonsterLevel => levelTiers.Select(tier => tier.MonsterLevelLimit).DefaultIfEmpty(initialLevel).Last();
        /// <summary>How many levels can be bought at once, besides one.</summary>
        internal int[] MonsterLevelSteps(CompletedResearchState completed) =>
            ClaimedLevelTiers(completed).Select(tier => tier.MonsterLevelStep).Where(step => step > 0).ToArray();
        /// <summary>The research that raises the limit next, or null.</summary>
        internal Project NextMonsterLevelProject(CompletedResearchState completed) => levelTiers.Skip(ClaimedLevelTiers(completed).Count()).FirstOrDefault();

        /// <summary>What the claimed research changes for healing and trap repair now.</summary>
        internal RestorationTerms Restoration(CompletedResearchState completed) => new RestorationTerms(
            Projects.Any(project => project.HealsFully && Claimed(completed, project.Id)),
            healingTiers.TakeWhile(tier => Claimed(completed, tier.Id)).Select(tier => tier.HealingDiscountPercent).LastOrDefault(),
            trapTiers.TakeWhile(tier => Claimed(completed, tier.Id)).Select(tier => tier.TrapDiscountPercent).LastOrDefault());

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
