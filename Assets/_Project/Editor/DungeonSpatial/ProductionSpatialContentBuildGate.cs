#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.EditorTools;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DungeonBuilder.M0.Editor.DungeonSpatial
{
    public enum ProductionSpatialBuildGateReason
    {
        None = 0,
        RecoveryFailure = 1,
        MissingRequiredProductionFile = 2,
        InstalledGeneratedSetValidationFailure = 3,
        LimitsFailure = 4,
        LocalizationFailure = 5,
        BootstrapSceneUnavailable = 6,
        MissingGameRoot = 7,
        DuplicateGameRoot = 8,
        MissingAssignment = 9,
        WrongAssetAssignment = 10,
        UnexpectedInternalValidationFailure = 11,
        InvalidBuildSceneComposition = 12,
        InvalidCompatibilityProfile = 13,
        UnauthorizedActiveCompatibilitySelection = 14,
        InvalidFloorConstructionConfiguration = 15,
        InvalidRoomContentPositionMigrationProfiles = 16,
        InvalidRoomContentSpatialOccupancy = 17,
        InvalidActualLevelCombatConfiguration = 18
    }

    public sealed class ProductionSpatialBuildGateResult
    {
        internal ProductionSpatialBuildGateResult(ProductionSpatialBuildGateReason reason, string detail)
        {
            Reason = reason;
            Detail = detail ?? string.Empty;
        }

        public bool Success => Reason == ProductionSpatialBuildGateReason.None;
        public ProductionSpatialBuildGateReason Reason { get; }
        public string Detail { get; }
    }

    public sealed class ProductionSpatialContentBuildGate
    {
        private readonly Func<ProductionSpatialBuildGateResult> recover;
        private readonly Func<ProductionSpatialBuildGateResult> validateInstalled;
        private readonly Func<string[], ProductionSpatialBuildGateResult> validateComposition;

        public ProductionSpatialContentBuildGate()
            : this(Recover, ValidateInstalledSet, ValidateComposition) { }

        internal ProductionSpatialContentBuildGate(Func<ProductionSpatialBuildGateResult> recover,
            Func<ProductionSpatialBuildGateResult> validateInstalled,
            Func<string[], ProductionSpatialBuildGateResult> validateComposition)
        {
            this.recover = recover ?? throw new ArgumentNullException(nameof(recover));
            this.validateInstalled = validateInstalled ?? throw new ArgumentNullException(nameof(validateInstalled));
            this.validateComposition = validateComposition ?? throw new ArgumentNullException(nameof(validateComposition));
        }

        public ProductionSpatialBuildGateResult Validate(string[] attemptedScenes)
        {
            try
            {
                ProductionSpatialBuildGateResult result = recover();
                if (!result.Success) return result;
                result = validateInstalled();
                if (!result.Success) return result;
                return validateComposition(attemptedScenes);
            }
            catch (Exception exception)
            {
                return Failure(ProductionSpatialBuildGateReason.UnexpectedInternalValidationFailure,
                    exception.GetType().FullName);
            }
        }

        private static ProductionSpatialBuildGateResult Recover()
        {
            ProductionSpatialPublicationResult result = ProductionSpatialContentPublicationService.RecoverProduction();
            return result.Success
                ? Success()
                : Failure(ProductionSpatialBuildGateReason.RecoveryFailure,
                    StableDetail(result.Status, result.Diagnostics));
        }

        internal static ProductionSpatialBuildGateResult ValidateInstalledSet()
        {
            ProductionSpatialBuildGateResult paths = ValidateRequiredPaths(
                ProductionSpatialGeneratedSetParser.RequiredPaths
                    .Concat(new[] { ProductionSpatialContentPublicationService.LimitsPath,
                        SpatialLayoutCompatibilityProfiles.ProductionPath,
                        RoomContentPositionMigrationProfiles.ProductionPath,
                        RoomContentSpatialOccupancyAuthority.ProductionPath }), File.Exists);
            if (!paths.Success) return paths;

            TextAsset manifest = AssetDatabase.LoadAssetAtPath<TextAsset>(ProductionSpatialGeneratedSetParser.ManifestPath);
            TextAsset catalog = AssetDatabase.LoadAssetAtPath<TextAsset>(ProductionSpatialGeneratedSetParser.CatalogPath);
            TextAsset english = AssetDatabase.LoadAssetAtPath<TextAsset>(ProductionSpatialGeneratedSetParser.EnglishPath);
            TextAsset limits = AssetDatabase.LoadAssetAtPath<TextAsset>(ProductionSpatialContentPublicationService.LimitsPath);
            TextAsset compatibility = AssetDatabase.LoadAssetAtPath<TextAsset>(SpatialLayoutCompatibilityProfiles.ProductionPath);
            TextAsset positionProfiles = AssetDatabase.LoadAssetAtPath<TextAsset>(
                RoomContentPositionMigrationProfiles.ProductionPath);
            TextAsset occupancy = AssetDatabase.LoadAssetAtPath<TextAsset>(
                RoomContentSpatialOccupancyAuthority.ProductionPath);
            if (manifest == null || catalog == null || english == null || limits == null || compatibility == null ||
                positionProfiles == null || occupancy == null)
                return Failure(ProductionSpatialBuildGateReason.MissingRequiredProductionFile, "AssetDatabaseImport");

            ProductionSpatialBuildGateResult loaded = ValidateLoadedAssets(manifest, catalog, new[] { english }, limits);
            if (!loaded.Success) return loaded;
            ProductionSpatialBuildGateResult retained = ValidateCompatibility(compatibility, manifest, catalog, new[] { english }, limits);
            if (!retained.Success) return retained;
            ProductionSpatialContentLoadResult spatial = ProductionSpatialContentLoader.Load(manifest, catalog, new[] { english }, limits);
            ProductionSpatialContentWorkloadLimitParseResult parsedLimits =
                ProductionSpatialContentWorkloadLimitParser.Parse(limits);
            SaveSpatialMigrationLimitsLoadResult saveLimits = SaveSpatialMigrationLimitsLoader.Load(
                AssetDatabase.LoadAssetAtPath<TextAsset>(SaveSpatialMigrationLimitsLoader.ProductionPath));
            ProductionSpatialBuildGateResult positionValidation = saveLimits.IsSuccess &&
                parsedLimits.Success && spatial.Success
                ? ValidatePositionMigrationProfiles(positionProfiles, spatial.Value,
                    parsedLimits.Limits, saveLimits.Profile.Canonical.Serialized,
                    CanonicalSaveSchemaVersions.CurrentWritableTarget)
                : Failure(ProductionSpatialBuildGateReason.InvalidRoomContentPositionMigrationProfiles,
                    "Dependency");
            if (!positionValidation.Success) return positionValidation;
            ProductionSpatialBuildGateResult occupancyValidation =
                ValidateRoomContentSpatialOccupancy(occupancy,
                    parsedLimits.Limits,
                    AssetDatabase.LoadAssetAtPath<TextAsset>(
                        "Assets/_Project/Data/Bootstrap/run_simulation_config.json"));
            if (!occupancyValidation.Success) return occupancyValidation;
            const string architecture = "Assets/_Project/Data/Production/Research/Dungeon_Builder_Research_Export_Bundle/architecture/";
            if (!saveLimits.IsSuccess || !FloorConstructionProfileSnapshot.TryParse(
                    Resources.Load<TextAsset>(FloorConstructionProfileSnapshot.ProductionResourcePath), spatial.Value,
                    saveLimits.Profile.Canonical, out FloorConstructionProfileSnapshot profiles) ||
                !profiles.TryResolve(spatial.Value.Catalog.Floors.Single(value => value.FloorDefinitionId == "spatial.floor.02").FloorIndex,
                    out FloorConstructionProfile profile) ||
                !FloorConstructionResearchAuthority.TryParse(AssetDatabase.LoadAssetAtPath<TextAsset>(architecture + "research_nodes.json"),
                    AssetDatabase.LoadAssetAtPath<TextAsset>(architecture + "tables.json"), saveLimits.Profile.Canonical,
                    out FloorConstructionResearchSnapshot research) ||
                FloorConstructionResearchAuthority.Resolve(new CompletedResearchState {
                    ProjectIds = new[] { research.ResearchId } }, research, profile) != null)
                return Failure(ProductionSpatialBuildGateReason.InvalidFloorConstructionConfiguration, "FloorConstruction");

            if (!ActualCombatContentAuthoring.ValidateInstalled(out string authoringDetail))
                return Failure(ProductionSpatialBuildGateReason.InvalidActualLevelCombatConfiguration, authoringDetail);

            try { MonsterProgressionRules.Load(); }
            catch (ArgumentException)
            { return Failure(ProductionSpatialBuildGateReason.InvalidActualLevelCombatConfiguration, ActualLevelCombatRules.Invalid); }

            return Success();
        }

        internal static ProductionSpatialBuildGateResult ValidatePositionMigrationProfiles(
            TextAsset positionProfiles, ProductionSpatialContentSnapshot spatial,
            SpatialContentValidationWorkloadLimits structuralLimits,
            SpatialSerializedInputLimits serializedLimits, int currentWritableTarget)
        {
            RoomContentPositionMigrationProfilesResult frozen =
                RoomContentPositionMigrationProfiles.ParseAndValidateFrozen(positionProfiles,
                    structuralLimits, serializedLimits, true);
            if (!frozen.Success)
                return Failure(ProductionSpatialBuildGateReason.InvalidRoomContentPositionMigrationProfiles,
                    "Frozen:" + StableDetail(null, frozen.Diagnostics));

            if (currentWritableTarget != RoomContentPositionMigrationProfiles.FrozenSourceSaveSchemaVersion)
                return Success();

            RoomContentPositionMigrationSourceBoundaryConformanceResult conformance =
                RoomContentPositionMigrationProfiles.ValidateSourceBoundaryConformance(
                    frozen.Value, spatial,
                    new SpatialValidationWorkloadLimits(structuralLimits.MaximumMaterializedTiles));
            return conformance.Success
                ? Success()
                : Failure(ProductionSpatialBuildGateReason.InvalidRoomContentPositionMigrationProfiles,
                    "SourceBoundary:" + StableDetail(null, conformance.Diagnostics));
        }

        internal static ProductionSpatialBuildGateResult ValidateRoomContentSpatialOccupancy(
            TextAsset occupancy, SpatialContentValidationWorkloadLimits limits,
            TextAsset runSimulationConfiguration) =>
            occupancy != null && BootstrapConfigValidationService.TryParseRunSimulationConfig(
                runSimulationConfiguration == null ? null : runSimulationConfiguration.text,
                out RunSimulationConfig configuration) &&
            RoomContentSpatialOccupancyAuthority.TryParse(occupancy.bytes,
                limits, configuration, out RoomContentSpatialOccupancySnapshot ignored)
                ? Success()
                : Failure(ProductionSpatialBuildGateReason.InvalidRoomContentSpatialOccupancy,
                    "RoomContentSpatialOccupancy");

        internal static ProductionSpatialBuildGateResult ValidateComposition(string[] attemptedScenes)
        {
            ProductionSpatialBuildGateResult scenes = ValidateBuildScenes(attemptedScenes);
            return scenes.Success ? ValidateBootstrapComposition(DevelopmentBuildUtility.BootstrapScenePath) : scenes;
        }

        internal static ProductionSpatialBuildGateResult ValidateBuildScenes(string[] attemptedScenes)
        {
            return attemptedScenes != null && attemptedScenes.Length == 1 &&
                   string.Equals(attemptedScenes[0], DevelopmentBuildUtility.BootstrapScenePath,
                       StringComparison.Ordinal)
                ? Success()
                : Failure(ProductionSpatialBuildGateReason.InvalidBuildSceneComposition,
                    attemptedScenes == null ? "Null" : string.Join(",", attemptedScenes));
        }

        internal static ProductionSpatialBuildGateResult ValidateRequiredPaths(IEnumerable<string> requiredPaths,
            Func<string, bool> exists)
        {
            foreach (string path in requiredPaths)
                if (!exists(path))
                    return Failure(ProductionSpatialBuildGateReason.MissingRequiredProductionFile, path);
            return Success();
        }

        internal static ProductionSpatialBuildGateResult ValidateBootstrapComposition(string scenePath,
            Action afterPreviewOpen = null, Func<string, Scene> openPreview = null)
        {
            if (!File.Exists(scenePath) || AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null)
                return Failure(ProductionSpatialBuildGateReason.BootstrapSceneUnavailable,
                    scenePath);

            Scene scene = default;
            try
            {
                scene = (openPreview ?? EditorSceneManager.OpenPreviewScene)(scenePath);
            }
            catch (Exception exception)
            {
                return Failure(ProductionSpatialBuildGateReason.BootstrapSceneUnavailable,
                    exception.GetType().FullName);
            }

            try
            {
                afterPreviewOpen?.Invoke();
                return ValidateOpenSceneComposition(scene);
            }
            finally
            {
                if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        internal static ProductionSpatialBuildGateResult ValidateOpenSceneComposition(Scene scene)
        {
            GameRoot[] roots = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<GameRoot>(true)).ToArray();
            return ValidateGameRootComposition(roots);
        }

        internal static ProductionSpatialBuildGateResult ValidateGameRootComposition(
            IReadOnlyList<GameRoot> roots)
        {
            if (roots.Count == 0) return Failure(ProductionSpatialBuildGateReason.MissingGameRoot, "GameRoot");
            if (roots.Count != 1) return Failure(ProductionSpatialBuildGateReason.DuplicateGameRoot, roots.Count.ToString());

            GameRoot gameRoot = roots[0];
            if (gameRoot.productionSpatialManifest == null || gameRoot.productionSpatialCatalog == null ||
                gameRoot.productionSpatialValidationLimits == null || gameRoot.productionSpatialLanguageTables == null ||
                gameRoot.productionSpatialLanguageTables.Length == 0 ||
                gameRoot.productionSpatialLanguageTables.Any(asset => asset == null) ||
                gameRoot.spatialLayoutCompatibilityProfilesJson == null ||
                gameRoot.roomContentPositionMigrationProfilesJson == null ||
                gameRoot.roomContentSpatialOccupancyJson == null)
                return Failure(ProductionSpatialBuildGateReason.MissingAssignment, "ProductionSpatialContent");

            if (!ExactPath(gameRoot.productionSpatialManifest, ProductionSpatialGeneratedSetParser.ManifestPath) ||
                !ExactPath(gameRoot.productionSpatialCatalog, ProductionSpatialGeneratedSetParser.CatalogPath) ||
                !ExactPath(gameRoot.productionSpatialValidationLimits, ProductionSpatialContentPublicationService.LimitsPath) ||
                !gameRoot.productionSpatialLanguageTables.Any(asset =>
                    ExactPath(asset, ProductionSpatialGeneratedSetParser.EnglishPath)) ||
                gameRoot.productionSpatialLanguageTables.Select(AssetDatabase.GetAssetPath)
                    .Distinct(StringComparer.Ordinal).Count() != gameRoot.productionSpatialLanguageTables.Length ||
                !ExactPath(gameRoot.spatialLayoutCompatibilityProfilesJson,
                    SpatialLayoutCompatibilityProfiles.ProductionPath) ||
                !ExactPath(gameRoot.roomContentPositionMigrationProfilesJson,
                    RoomContentPositionMigrationProfiles.ProductionPath) ||
                !ExactPath(gameRoot.roomContentSpatialOccupancyJson,
                    RoomContentSpatialOccupancyAuthority.ProductionPath))
                return Failure(ProductionSpatialBuildGateReason.WrongAssetAssignment, "ProductionSpatialContent");

            ProductionSpatialBuildGateResult loaded = ValidateLoadedAssets(gameRoot.productionSpatialManifest, gameRoot.productionSpatialCatalog,
                gameRoot.productionSpatialLanguageTables, gameRoot.productionSpatialValidationLimits);
            return loaded.Success ? ValidateCompatibility(gameRoot.spatialLayoutCompatibilityProfilesJson,
                gameRoot.productionSpatialManifest, gameRoot.productionSpatialCatalog,
                gameRoot.productionSpatialLanguageTables, gameRoot.productionSpatialValidationLimits) : loaded;
        }

        internal static ProductionSpatialBuildGateResult ValidateCompatibility(TextAsset compatibility,
            TextAsset manifest, TextAsset catalog, IReadOnlyList<TextAsset> languages, TextAsset limits)
        {
            ProductionSpatialContentLoadResult spatial = ProductionSpatialContentLoader.Load(manifest, catalog, languages, limits);
            ProductionSpatialContentWorkloadLimitParseResult parsedLimits =
                ProductionSpatialContentWorkloadLimitParser.Parse(limits);
            if (!spatial.Success || !parsedLimits.Success)
                return Failure(ProductionSpatialBuildGateReason.InvalidCompatibilityProfile, "Dependency");
            SpatialLayoutCompatibilityResult result = SpatialLayoutCompatibilityProfiles.ParseAndValidate(
                compatibility, spatial.Value, parsedLimits.Limits, null, true);
            if (result.Success) return Success();
            bool onlyUnauthorized = result.Diagnostics.Length == 1 &&
                result.Diagnostics[0] == SpatialLayoutCompatibilityDiagnostic.UnauthorizedActiveProductionSelection;
            return Failure(onlyUnauthorized
                ? ProductionSpatialBuildGateReason.UnauthorizedActiveCompatibilitySelection
                : ProductionSpatialBuildGateReason.InvalidCompatibilityProfile,
                StableDetail(null, result.Diagnostics));
        }

        private static bool ExactPath(UnityEngine.Object asset, string expected) =>
            string.Equals(AssetDatabase.GetAssetPath(asset), expected, StringComparison.Ordinal);

        internal static ProductionSpatialBuildGateResult ValidateLoadedAssets(TextAsset manifest, TextAsset catalog,
            IReadOnlyList<TextAsset> languages, TextAsset limits) =>
            FromLoadResult(ProductionSpatialContentLoader.Load(manifest, catalog, languages, limits));

        internal static ProductionSpatialBuildGateResult FromLoadResult(ProductionSpatialContentLoadResult result)
        {
            if (result.Success) return Success();
            ProductionSpatialContentLoadingDiagnostic[] diagnostics = result.Diagnostics;
            ProductionSpatialBuildGateReason reason = diagnostics.Any(value =>
                    value == ProductionSpatialContentLoadingDiagnostic.MissingLimits ||
                    value == ProductionSpatialContentLoadingDiagnostic.InvalidWorkloadLimits ||
                    value == ProductionSpatialContentLoadingDiagnostic.WorkloadExceeded)
                ? ProductionSpatialBuildGateReason.LimitsFailure
                : diagnostics.Any(value => value == ProductionSpatialContentLoadingDiagnostic.InvalidLanguageTable ||
                    value == ProductionSpatialContentLoadingDiagnostic.BlankLanguageIdentity ||
                    value == ProductionSpatialContentLoadingDiagnostic.MissingEnglish ||
                    value == ProductionSpatialContentLoadingDiagnostic.DuplicateLanguageIdentity ||
                    value == ProductionSpatialContentLoadingDiagnostic.LocalizationCoverageInvalid)
                    ? ProductionSpatialBuildGateReason.LocalizationFailure
                    : ProductionSpatialBuildGateReason.InstalledGeneratedSetValidationFailure;
            return Failure(reason, StableDetail(null, diagnostics));
        }

        private static string StableDetail<TDiagnostic>(object status,
            IEnumerable<TDiagnostic> diagnostics) =>
            (status == null ? string.Empty : status + ":") +
            string.Join(",", diagnostics.Select(value => value.ToString()).OrderBy(value => value, StringComparer.Ordinal));

        internal static ProductionSpatialBuildGateResult Success() =>
            new ProductionSpatialBuildGateResult(ProductionSpatialBuildGateReason.None, string.Empty);

        internal static ProductionSpatialBuildGateResult Failure(ProductionSpatialBuildGateReason reason,
            string detail) => new ProductionSpatialBuildGateResult(reason, detail);
    }
}
#endif
