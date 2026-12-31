using System;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Immutable consumed-byte bundle. All dependent services are constructed from
    // these retained bytes; a later Resources.Load cannot supply identity evidence.
    internal sealed class RecoveryRuntimeInputs
    {
        internal RecoveryContextIdentity Identity { get; }
        internal ResearchTimingRules ResearchTiming { get; }
        internal ResearchProjectCatalog ResearchProjects { get; }
        internal RunSimulationConfig Configuration { get; }
        internal LootConfig Loot { get; }
        internal ContentBootstrap Bootstrap { get; }
        internal PassiveOnlineManaConfigurationSnapshot Passive { get; }
        internal StructuralEconomySnapshot Economy { get; }
        internal MonsterRecoveryRules Monsters { get; }
        internal MonsterProgressionRules Progression => Monsters.Progression;
        internal ActiveManaRules ActiveMana { get; }
        internal TrapRestorationRules TrapRestoration { get; }
        internal LivingDungeonForegroundConfig OneFloor { get; }
        internal LivingDungeonForegroundConfig TwoFloor { get; }
        internal RoomContentSpatialOccupancySnapshot Occupancy { get; }
        internal SpatialLayoutCompatibilitySnapshot Compatibility { get; }
        private readonly string configurationValues, combatValues, bootstrapValues, lootValues, occupancyValues;

        internal RecoveryRuntimeInputs(byte[][] bytes, ProductionSpatialContentSnapshot production,
            SpatialContentValidationWorkloadLimits structuralLimits, CanonicalSpatialSerializationLimits limits,
            IEnumerable<byte[]> researchRules = null, IEnumerable<string> researchSelections = null,
            byte[] starterResearchSelection = null, byte[] researchProjects = null, byte[] activeMana = null,
            byte[] trapRestoration = null, byte[] progression = null, byte[] actualCombat = null, byte[] revivalRestoration = null)
        {
            byte[] retainedActiveMana = activeMana == null ? null : (byte[])activeMana.Clone();
            if (retainedActiveMana != null) ActiveMana = new ActiveManaRules(retainedActiveMana, limits.Serialized);
            byte[] retainedTraps = trapRestoration == null ? null : (byte[])trapRestoration.Clone();
            if (retainedTraps != null) TrapRestoration = new TrapRestorationRules(retainedTraps, limits.Serialized);
            var actualRules = actualCombat == null ? null : new ActualLevelCombatRules(actualCombat);
            byte[] retainedProgression = progression == null ? null : (byte[])progression.Clone();
            var progressionRules = retainedProgression == null ? null : new MonsterProgressionRules(retainedProgression, actualRules);
            byte[] retainedRevival = revivalRestoration == null ? null : (byte[])revivalRestoration.Clone();
            Identity = new RecoveryContextIdentity(bytes, retainedActiveMana, retainedTraps, retainedProgression, actualRules?.Source, retainedRevival);
            string Text(int index) => new UTF8Encoding(false, true).GetString(Identity.GetInput(index));
            if (!BootstrapConfigValidationService.TryParseRunSimulationConfig(Text(0), out var config) ||
                production == null ||
                !ProductionSpatialGeneratedSetParser.SerializeCanonical(production.Manifest).AsSpan().SequenceEqual(Identity.GetInput(4)) ||
                !ProductionSpatialGeneratedSetParser.SerializeCanonical(production.Catalog).AsSpan().SequenceEqual(Identity.GetInput(5)))
                throw new ArgumentException(RecoveryEpisode.ContextMismatch);
            Configuration = config;
            var passive = PassiveOnlineManaConfigurationSnapshot.Load(Identity.GetInput(1), limits);
            if (!passive.IsSuccess || !StructuralEconomySnapshot.TryParse(Identity.GetInput(2), production.Catalog, limits, out var economy))
                throw new ArgumentException(RecoveryEpisode.ContextMismatch);
            Passive = passive.Value; Economy = economy;
            Monsters = MonsterRecoveryRules.CaptureBound(config, Identity.GetInput(3), progressionRules, retainedRevival);
            if (actualRules != null && actualRules.EnabledMonsterIds.Where(progressionRules.IsKind).Any(option =>
                !progressionRules.TryGetStats(option, Monsters.InitialLevel, out var stats) || stats.MaxHealth != Monsters.MaximumHealth(option)))
                throw new ArgumentException(RecoveryEpisode.ContextMismatch);
            OneFloor = LivingDungeonForegroundConfig.Parse(Identity.GetInput(6));
            TwoFloor = LivingDungeonForegroundConfig.Parse(Identity.GetInput(7));
            if (OneFloor.TwoFloor || !TwoFloor.TwoFloor || OneFloor.UnitsPerSecond != TwoFloor.UnitsPerSecond ||
                !RoomContentSpatialOccupancyAuthority.TryParse(Identity.GetInput(8), structuralLimits, config, out var occupancy))
                throw new ArgumentException(RecoveryEpisode.ContextMismatch);
            Occupancy = occupancy;
            var compatibility = SpatialLayoutCompatibilityProfiles.ParseAndValidate(Identity.GetInput(9), production, structuralLimits,
                enforceProductionReleasePolicy: true);
            if (!compatibility.Success) throw new ArgumentException(RecoveryEpisode.ContextMismatch);
            Compatibility = compatibility.Value;
            Bootstrap = JsonUtility.FromJson<ContentBootstrap>(Text(10));
            Loot = BootstrapConfigValidationService.TryParseLootConfig(Text(11));
            if (Bootstrap?.schema != "content_bootstrap" || Bootstrap.schemaVersion != 1 || Bootstrap.tickSeconds <= 0 ||
                Bootstrap.timeRules == null || Bootstrap.timeRules.detectClockSkewSeconds <= 0 ||
                Bootstrap.timeRules.activeSaveIntervalSeconds <= 0 || Loot == null ||
                !LootRollResolver.Resolve(Loot, config.LootTableId, 0).success ||
                Loot.tables?.Any(t => t.id == config.LootTableId) != true || !ResearchValid(null))
                throw new ArgumentException(RecoveryEpisode.ContextMismatch);
            ResearchTiming = new ResearchTimingRules(researchRules ?? Array.Empty<byte[]>(),
                researchSelections ?? Array.Empty<string>(), OneFloor.UnitsPerSecond, limits.Serialized,
                starterResearchSelection, config.MvpFirstSessionObjective?.AnalysisResearchProjectId,
                Bootstrap.researchPendingScaffold?.slotId);
            if (researchProjects != null)
                ResearchProjects = new ResearchProjectCatalog(researchProjects, ResearchTiming, limits.Serialized, progressionRules);
            // A project unlocks an item or a class of the monsters, and every class needs one.
            if (ResearchProjects != null && progressionRules != null && (ResearchProjects.Projects.Any(project =>
                    project.UnlocksOptionId.Length != 0 && !progressionRules.IsClass(project.UnlocksOptionId) &&
                    !MvpDungeonPlacements.MvpDungeonPlacementIds.IsAllowedOption(project.UnlocksOptionId)) ||
                actualRules.EnabledMonsterIds.Where(progressionRules.IsClass).Any(profile => ResearchProjects.Missing(profile, null) == null) ||
                ResearchProjects.FinalMonsterLevel > progressionRules.MaximumLevel ||
                // Who has researched an advanced class or the class of a form has what comes before it, too.
                ResearchProjects.Projects.Any(project => progressionRules.IsClass(project.UnlocksOptionId) &&
                    progressionRules.Through(project.UnlocksOptionId) is string lower && ResearchProjects.Missing(lower, null).Id != project.PrerequisiteProjectId)))
                throw new ArgumentException(RecoveryEpisode.ContextMismatch);
            // Every Core level after the first has its research, which needs the one before it.
            if (ResearchProjects != null && Economy.CoreLevels.Skip(1).Any(level => !ResearchProjects.TryProject(level.CoreResearchId, out var project) ||
                level.CoreLevel > 2 && project.PrerequisiteProjectId != Economy.CoreLevels[level.CoreLevel - 2].CoreResearchId))
                throw new ArgumentException(RecoveryEpisode.ContextMismatch);
            if (TrapRestoration != null && ResearchProjects == null) throw new ArgumentException(RecoveryEpisode.ContextMismatch);
            // Derived process-local mutation guards, never digest inputs or save
            // authority. Identity continues to bind the exact validated bytes.
            configurationValues = JsonUtility.ToJson(Configuration);
            combatValues = JsonUtility.ToJson(Configuration.CombatC0);
            bootstrapValues = JsonUtility.ToJson(Bootstrap);
            lootValues = JsonUtility.ToJson(Loot);
            occupancyValues = JsonUtility.ToJson(Occupancy.Value);
        }

        internal CorridorTrapPermission? TrapPermission(CompletedResearchState completed) =>
            TrapRestoration == null ? (CorridorTrapPermission?)null : ResearchProjects.TrapPermission(completed);

        // These legacy DTOs expose mutable fields. Reference identity alone must
        // not let a changed value execute under the original immutable digest.
        // CombatC0 is explicitly included because the legacy config serializer
        // intentionally excludes it. No reload, rebinding or repaired value.
        internal bool ConsumedValuesStillBound(RoomContentSpatialOccupancySnapshot contextOccupancy)
        {
            try {
                return string.Equals(configurationValues, JsonUtility.ToJson(Configuration), StringComparison.Ordinal) &&
                    string.Equals(combatValues, JsonUtility.ToJson(Configuration.CombatC0), StringComparison.Ordinal) &&
                    string.Equals(bootstrapValues, JsonUtility.ToJson(Bootstrap), StringComparison.Ordinal) &&
                    string.Equals(lootValues, JsonUtility.ToJson(Loot), StringComparison.Ordinal) &&
                    string.Equals(occupancyValues, JsonUtility.ToJson(Occupancy.Value), StringComparison.Ordinal) &&
                    contextOccupancy != null && string.Equals(occupancyValues, JsonUtility.ToJson(contextOccupancy.Value), StringComparison.Ordinal);
            } catch { return false; }
        }

        // Existing pure Research authorities validate the actual saved state.
        // No tick, completion mutation, claim or reward occurs during validation.
        internal bool ResearchValid(SaveData save)
        {
            var authority = PlayerResearchClaimAuthorityResolver.Resolve(Configuration.MvpFirstSessionObjective?.AnalysisResearchProjectId,
                false, save?.researchPending, save?.researchProgress, save?.completedResearch,
                Bootstrap.researchPendingScaffold, Bootstrap.researchProgressScaffold,
                Bootstrap.researchCompletionEligibilityScaffold, Bootstrap.researchCompletionClaimScaffold,
                Bootstrap.researchVerificationScaffold, new GateEvaluationResult(false, string.Empty), new GateEvaluationResult(false, string.Empty));
            if (!authority.RuleResolved) return false;
            if (save?.researchPending == null) return save?.researchProgress == null;
            return ResearchCompletionEligibilityResolver.Resolve(save.researchPending, save.researchProgress,
                Bootstrap.researchCompletionEligibilityScaffold).RuleResolved;
        }

        internal string ValidateCurrentResearch(SaveData save, ContractJsonNode wire, long? closed)
        {
            var progress = save.researchProgress;
            var pending = save.researchPending;
            if (pending == null || progress == null)
                return pending == null && progress == null && ResearchValid(save) ? null : ResearchTimingRules.StateInvalid;
            return ValidateResearchSlot(save, pending, progress, wire, closed, Bootstrap.researchPendingScaffold.slotId);
        }

        internal string ValidateBlueprintResearch(SaveData save, ContractJsonNode wire, long? closed)
        {
            if (wire == null || wire.Kind == ContractJsonKind.Null) return null;
            var issues = new SpatialIssueCollector(4);
            if (save.researchBlueprint?.Pending == null || save.researchBlueprint.Progress == null ||
                !ContractJson.ValidateShape(wire, new[] { "Pending", "Progress" }, issues) ||
                wire.Fields[0].Value.Kind != ContractJsonKind.Object)
                return ResearchTimingRules.StateInvalid;
            return ValidateResearchSlot(save, save.researchBlueprint.Pending, save.researchBlueprint.Progress,
                wire.Fields[1].Value, closed, ResearchProjectCatalog.BlueprintSlotId);
        }

        private string ValidateResearchSlot(SaveData save, ResearchPendingState pending, ResearchProgressState progress,
            ContractJsonNode wire, long? closed, string slot)
        {
            const string invalid = ResearchTimingRules.StateInvalid;
            bool starter = slot == Bootstrap.researchPendingScaffold.slotId &&
                pending.ProjectId == Configuration.MvpFirstSessionObjective?.AnalysisResearchProjectId;
            if (pending.SlotId != slot ||
                !starter && (ResearchProjects == null || !ResearchProjects.TryProject(pending.ProjectId, out var project) ||
                    project.SlotId != pending.SlotId) ||
                progress.SlotId != pending.SlotId || progress.ProjectId != pending.ProjectId ||
                save.completedResearch?.ProjectIds?.Contains(pending.ProjectId, StringComparer.Ordinal) == true ||
                wire?.Kind != ContractJsonKind.Object)
                return invalid;

            var cut = wire.Fields.SingleOrDefault(field =>
                string.Equals(field.Key, "StartClosedThrough", StringComparison.OrdinalIgnoreCase));
            if (cut.Value == null && progress.RuleSourceIdUsed == Bootstrap.researchProgressScaffold.ruleSourceId)
                return starter && !progress.UsesOfflineTiming && progress.OfflineEligible100ns == 0 &&
                    ResearchValid(save) && (!progress.CompletionPending ||
                    progress.ProgressUnits >= Bootstrap.researchCompletionEligibilityScaffold.requiredProgressUnits)
                    ? null : invalid;

            string reason = ResearchTiming.Resolve(progress.RuleSourceIdUsed, out var rule);
            if (reason != null) return reason;
            if (rule.ProjectId != progress.ProjectId || rule.SlotId != progress.SlotId) return ResearchTimingRules.Mismatch;
            if (cut.Key != "StartClosedThrough" ||
                !RecoveryEpisode.TryInteger(cut.Value, out long start) || start != progress.StartClosedThrough ||
                closed == null || start < 0 || start > closed)
                return invalid;
            var known = wire.Fields.Where(field => DetachedRecognizedSaveStateSnapshot.ResearchProgressMembers
                .Any(member => string.Equals(field.Key, member, StringComparison.OrdinalIgnoreCase))).ToArray();
            var expected = DetachedRecognizedSaveStateSnapshot.ResearchProgressMembers.Take(rule.AllowsOffline ? 8 : 6);
            if (!known.Select(field => field.Key).SequenceEqual(expected) ||
                !RecoveryEpisode.TryInteger(known[2].Value, out long earned) ||
                earned > ResearchTimingRule.MaximumExactUnits || progress.ProgressUnits != earned ||
                !ContractJson.String(known[0].Value, out string wireSlot) || wireSlot != progress.SlotId ||
                !ContractJson.String(known[1].Value, out string wireProject) || wireProject != progress.ProjectId ||
                known[3].Value.Kind != ContractJsonKind.Boolean || (known[3].Value.Text == "true") != progress.CompletionPending ||
                !ContractJson.String(known[4].Value, out string reference) || reference != rule.Reference)
                return invalid;

            if (rule.AllowsOffline != progress.UsesOfflineTiming ||
                rule.AllowsOffline && (known[6].Value.Kind != ContractJsonKind.Boolean || known[6].Value.Text != "true" ||
                    !RecoveryEpisode.TryInteger(known[7].Value, out long offline) || offline != progress.OfflineEligible100ns ||
                    offline > rule.MaximumOfflineEligible100ns) ||
                !rule.AllowsOffline && progress.OfflineEligible100ns != 0)
                return invalid;
            long tickWidth = (long)Bootstrap.tickSeconds * OneFloor.UnitsPerSecond;
            return earned == rule.EarnedThrough(start, closed.Value, tickWidth, progress.OfflineEligible100ns) &&
                progress.CompletionPending == (earned == rule.RequiredUnits) ? null : invalid;
        }

        internal bool SupportsProfile(LivingDungeonProfile profile)
        {
            if (profile == null || !LivingDungeonForegroundConfig.IsProduction(profile.Id)) return false;
            if (!profile.BaseBudget.IsValid) return false;
            var expected = (profile.Id == OneFloor.Id ? OneFloor : TwoFloor).CreateProfile(profile.BaseBudget);
            return profile.MaximumActive == expected.MaximumActive && profile.MaximumRetained == expected.MaximumRetained &&
                profile.MaximumCheckpointBytes == expected.MaximumCheckpointBytes && profile.MaximumPartyReplay == expected.MaximumPartyReplay &&
                profile.MaximumTotalReplay == expected.MaximumTotalReplay && profile.MaximumBaseSaveBytes == expected.MaximumBaseSaveBytes &&
                profile.MaximumOwnerBytes == expected.MaximumOwnerBytes && profile.MaximumCombatWork == expected.MaximumCombatWork &&
                profile.QualificationPostureId == expected.QualificationPostureId && profile.QualificationTiming != null &&
                profile.QualificationTiming.UnitsPerTileEdge == expected.QualificationTiming.UnitsPerTileEdge &&
                profile.QualificationTiming.MonsterInteractionUnits == expected.QualificationTiming.MonsterInteractionUnits &&
                profile.QualificationTiming.TrapInteractionUnits == expected.QualificationTiming.TrapInteractionUnits &&
                profile.QualificationTiming.LootInteractionUnits == expected.QualificationTiming.LootInteractionUnits &&
                profile.QualificationTiming.FloorTransferUnits == expected.QualificationTiming.FloorTransferUnits;
        }
    }
}
