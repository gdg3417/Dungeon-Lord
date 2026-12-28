using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonLayout;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using DungeonBuilder.M0.Gameplay.Structures;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace DungeonBuilder.M0
{
    public partial class GameRoot : MonoBehaviour
    {
        public static GameRoot Instance { get; private set; }

        [Header("JSON TextAssets (drag your .json files here)")]
        public TextAsset contentBootstrapJson;
        public TextAsset buildConfigJson;
        public TextAsset schemaVersionsJson;
        public TextAsset contentManifestJson;
        public TextAsset devCommandsJson;
        public TextAsset stringTableJson;
        public TextAsset heatRuntimeJson;
        public TextAsset structureSimulationConfigJson;
        public TextAsset runSimulationConfigJson;
        public TextAsset lootConfigJson;

        [Header("Production Dungeon Spatial Content (inactive)")]
        public TextAsset productionSpatialManifest;
        public TextAsset productionSpatialCatalog;
        public TextAsset[] productionSpatialLanguageTables;
        public TextAsset productionSpatialValidationLimits;
        public TextAsset spatialLayoutCompatibilityProfilesJson;
        public TextAsset saveSpatialMigrationLimitsJson;
        public TextAsset structuralContentRemovalPolicyJson;
        public TextAsset roomContentPositionMigrationProfilesJson;
        public TextAsset roomContentSpatialOccupancyJson;

        [Header("Production Research Content")]
        public TextAsset architectureResearchNodesJson;
        public TextAsset architectureResearchTablesJson;

        [Header("UI")]
        public BootstrapOverlay overlay;

        public SimpleLogger Logger { get; private set; }
        public ContentService Content { get; private set; }
        public SaveService SaveService { get; private set; }
        /// <summary>The clock of the system before the native dungeon. In native play nobody can make one.</summary>
        public TimeService TimeService
        {
            get => _timeService;
            private set => _timeService = value == null || !IsNativePlay ? value : throw new InvalidOperationException(RecoveryEpisode.Invalid);
        }
        private TimeService _timeService;
        public ITelemetryService Telemetry { get; private set; }
        public IKpiService Kpi { get; private set; }
        public SaveData Save { get; private set; }
        public StructuralEditPreview StructuralConstructionPreview { get; private set; }
        public StructuralEditPreview StructuralRenovationPreview { get; private set; }
        public StructuralEditPreview StructuralDeletionPreview { get; private set; }
        public OptionalBranchEditPreview OptionalBranchPreview { get; private set; }
        public FloorConstructionPreview FloorConstructionPreview { get; private set; }
        public string StructuralConstructionReasonKey { get; private set; } = string.Empty;
        public SaveSpatialMigrationLimitsProfile SaveSpatialMigrationLimits { get; private set; }
        public RunSimulationConfig RunSimulationConfig => _runSimulationService != null ? _runSimulationService.Config : recoveryRuntimeInputs?.Configuration;
        public ProductionSpatialContentSnapshot ProductionSpatialContent => Content?.ProductionSpatialContent;

        public string BannerMessage { get; private set; } = string.Empty;
        public string LastRunRejectionReasonKey { get; private set; } = string.Empty;
        public string PendingStateLine { get; private set; } = "Pending: None";
        public string GateStatusLine { get; private set; } = "Gate: unknown";
        public string KpiLine { get; private set; } = "KPI: n/a";
        public string HeatLine { get; private set; } = "Heat: 0.00";
        public string TickLine { get; private set; } = "Tick: 0";
        public string ManaLine { get; private set; } = "Mana: 0.00";
        public string PassiveManaLine { get; private set; } = string.Empty;
        public string OfflinePassiveManaLine { get; private set; } = string.Empty;
        public string SaveLine { get; private set; } = "Save: n/a";
        public string PauseLine { get; private set; } = "Pause: Running";
        public string RunLine { get; private set; } = "ui.run.none";
        public string RunHistoryLine { get; private set; } = "ui.run.history_position_format";
        public string RunBreakdownLine { get; private set; } = string.Empty;
        public string RunFeedbackLine { get; private set; } = string.Empty;
        public string RunLootLine { get; private set; } = string.Empty;
        public string RunSurvivalLine { get; private set; } = string.Empty;
        public string RunExtractionLine { get; private set; } = string.Empty;
        public string RunHeatCoolingLine { get; private set; } = string.Empty;
        public string RunHeatDeltaLine { get; private set; } = string.Empty;
        public string RunHeatApplicationLine { get; private set; } = string.Empty;
        public string CurrentHeatTierLine { get; private set; } = string.Empty;
        public string RunAdventurerAttractionLine { get; private set; } = string.Empty;
        public string RunAdventurerInterestForecastLine { get; private set; } = string.Empty;
        public string RunAdventurerDemandBudgetLine { get; private set; } = string.Empty;
        public string OfflineSummaryLine { get; private set; } = "ui.dev.offline_summary_format";
        public string ResearchPendingLine { get; private set; } = "ui.dev.research_pending_format";
        public string ResearchPendingValidationLine { get; private set; } = "ui.dev.research_pending_validation_format";
        public string ResearchProgressLine { get; private set; } = "ui.dev.research_progress_format";
        public string ResearchProgressStateLine { get; private set; } = "ui.dev.research_progress_state_format";
        public string ResearchCompletionEligibilityLine { get; private set; } = "ui.dev.research_completion_eligibility_format";
        public string ResearchCompletionPendingApplyLine { get; private set; } = "ui.dev.research_completion_pending_apply_format";
        public string ResearchCompletionClaimReadinessLine { get; private set; } = "ui.dev.research_completion_claim_readiness_format";
        public string CompletedResearchStateLine { get; private set; } = "ui.dev.completed_research_state_format";
        public string ResearchCompletionClaimApplyLine { get; private set; } = "ui.dev.research_completion_claim_apply_format";
        public string ResearchStatusPresentationLine { get; private set; } = "ui.dev.research_status_presentation_format";
        public string PlayerResearchAuthorityLine { get; private set; } = "ui.dev.player_research_authority_format";
        public string ResearchStatusSafetyLine { get; private set; } = "ui.dev.research_status_safety_format";
        public string ResearchVerificationBoundaryLine { get; private set; } = "ui.dev.research_verification_boundary_format";
        public string ResearchVerificationSafetyLine { get; private set; } = "ui.dev.research_verification_safety_format";

        private AppStateMachine _sm;
#if UNITY_EDITOR
        private string _editorFallbackWarningLine = string.Empty;
#endif

        private readonly IRestrictedActionGate _restrictedActionGate = new RestrictedActionGateService();
        private readonly IHeatSystem _heatSystem = new HeatSystem();
        private readonly PlacementService _placementService = new PlacementService();
        private StructureSimulationPass _structureSimulationPass;
        private StructuralEconomySnapshot _structuralEconomy;
        private PassiveOnlineManaConfigurationSnapshot _passiveManaConfiguration;
        private CanonicalPassiveManaService _passiveManaService;
        private CanonicalOfflinePassiveManaService _offlinePassiveManaService;
        private RunSimulationConfig _offlineHeatConfiguration;
        private ITimeSource _offlineTimeSource = new SystemTimeSource();
        private OfflinePassiveManaResult _latestOfflinePassiveManaResult;
        private bool _resumeOfflineBoundaryPersisted;
        private ActivePlaySaveScheduler _activePlaySaveScheduler;
        private int _configuredSimulationTickSeconds;
        private RunSimulationService _runSimulationService;
        private bool _explicitSaveDeleteQuiesced;
        private OfflineSummaryResolver _offlineSummaryResolver;
        private int _selectedFloorIndex;
        private int _selectedSlotIndex;
        private int _selectedRunHistoryIndex = -1;
        private TileCoordinate _selectedRoomLocalContentPosition;
        private long _activeSessionTickCount;

        public bool DevPanelEnabled { get; private set; }
        public bool IsOnline { get; private set; } = true;
        public bool VerificationPending { get; private set; }
        public double CurrentHeat { get; private set; }
        public double HeatDecayPerTick { get; private set; } = 0.1d;

        public string BuildLine { get; private set; } = "Build: unknown";
        public string StateLine => "State: " + (_sm != null ? _sm.CurrentStateName : "None");
        public int SelectedFloorIndex => _selectedFloorIndex;
        private string _selectedCanonicalFloorInstanceId;
        private string _selectedCanonicalRoomInstanceId;
        public SavedSpatialFloor SelectedCanonicalFloor
        {
            get
            {
                SavedSpatialFloor[] floors = Save?.validatedCanonicalSpatialState?.Floors ?? Array.Empty<SavedSpatialFloor>();
                if (_selectedCanonicalFloorInstanceId == null)
                    _selectedCanonicalFloorInstanceId = floors.OrderBy(value => value.FloorIndex)
                        .ThenBy(value => value.FloorInstanceId, StringComparer.Ordinal).FirstOrDefault()?.FloorInstanceId;
                SavedSpatialFloor[] matches = floors.Where(value => value.FloorInstanceId == _selectedCanonicalFloorInstanceId).ToArray();
                return matches.Length == 1 ? matches[0] : null;
            }
        }
        public string SelectedCanonicalFloorInstanceId => SelectedCanonicalFloor?.FloorInstanceId;
        public RoomSpatialInstance[] SelectedCanonicalRooms => (SelectedCanonicalFloor?.Layout?.Rooms ??
            Array.Empty<RoomSpatialInstance>()).OrderBy(value => value.RoomInstanceId, StringComparer.Ordinal).ToArray();
        public string SelectedCanonicalRoomInstanceId
        {
            get
            {
                RoomSpatialInstance[] rooms = SelectedCanonicalRooms;
                if (Save?.validatedCanonicalSpatialState?.Floors?.Length == 1)
                    return ResolveCanonicalMutationTargetRoomId(Save, RunSimulationConfig, Content?.ProductionSpatialContent,
                        CanonicalMvpRouteProjection.InspectWithProductionContent(Save, Content?.ProductionSpatialContent).Rooms);
                if (!rooms.Any(value => value.RoomInstanceId == _selectedCanonicalRoomInstanceId))
                    _selectedCanonicalRoomInstanceId = rooms.FirstOrDefault()?.RoomInstanceId;
                return _selectedCanonicalRoomInstanceId;
            }
        }
        public int SelectedSlotIndex => _selectedSlotIndex;
        public TileCoordinate SelectedRoomLocalContentPosition => _selectedRoomLocalContentPosition;
        public void AdjustSelectedRoomLocalContentPosition(int deltaX, int deltaY)
        {
            long x = (long)_selectedRoomLocalContentPosition.X + deltaX;
            long y = (long)_selectedRoomLocalContentPosition.Y + deltaY;
            if (x >= int.MinValue && x <= int.MaxValue && y >= int.MinValue && y <= int.MaxValue)
                _selectedRoomLocalContentPosition = new TileCoordinate((int)x, (int)y);
        }
        public double PassiveManaPerHourForPresentation => _passiveManaService?
            .ResolveRate(Save, RunSimulationConfig)?.ManaPerHour ?? double.NaN;

        public MvpPlayerLoopSummary ResolveMvpPlayerLoopSummary()
        {
            RunSimulationConfig config = _runSimulationService != null ? _runSimulationService.Config : null;
            return MvpPlayerLoopSummaryPresenter.Resolve(
                Save,
                config,
                GetResearchCompletionEligibilityScaffoldConfig(),
                GetResearchVerificationScaffoldConfig(),
                GetResearchUnlockBridgeConfig(),
                CreatePlayerResearchActionHandler().ResolvePaidAuthority(),
                Content?.ProductionSpatialContent);
        }

        public GuidedMvpActionPathSummary ResolveGuidedMvpActionPath(MvpPlayerLoopSummary summary = null)
        {
            return GuidedMvpActionPathPresenter.Resolve(Save, summary ?? ResolveMvpPlayerLoopSummary());
        }

        public PlayerResearchActionResult ResolvePlayerResearchState() => ResolveProductionResearchState();

        public PlayerResearchActionResult StartConfiguredPlayerResearch() => StartProductionResearch();

#if UNITY_EDITOR
        // Synthetic free starts are used only by historical Editor fixtures.
        internal PlayerResearchActionResult ResolveUnpaidResearchStateForTests() =>
            CreatePlayerResearchActionHandler().ResolveState();

        internal PlayerResearchActionResult StartUnpaidResearchForTests() =>
            StartPlayerResearch(CreatePlayerResearchActionHandler());

        private PlayerResearchActionResult StartPlayerResearch(PlayerResearchActionHandler handler)
        {
            PlayerResearchActionResult result = handler.Start();
            if (result.RecoveryRequired) ForegroundFault(result.PersistenceReason);
            RefreshOfflineSummaryLines();
            return result;
        }
#endif

        internal PlayerResearchActionResult ResolveProductionResearchState() =>
            ResolveProductionResearchState(RunSimulationConfig?.MvpFirstSessionObjective?.AnalysisResearchProjectId);

        internal PlayerResearchActionResult StartProductionResearch() => StartConfiguredPaidResearch();

        internal PlayerResearchActionResult ResolveProductionResearchState(string projectId) =>
            CreateProductionResearchActionHandler(projectId)?.ResolvePaidState() ??
            PlayerResearchActionHandler.UnavailableProject();

        internal PlayerResearchActionResult StartProductionResearch(string projectId) =>
            StartConfiguredPaidResearch(projectId);

        internal PlayerResearchActionResult ClaimProductionResearch(string projectId) =>
            FinishResearchAction(CreateProductionResearchActionHandler(projectId)?.Claim() ??
                PlayerResearchActionHandler.UnavailableProject());

        internal PlayerResearchActionResult StartConfiguredPaidResearch() =>
            StartConfiguredPaidResearch(RunSimulationConfig?.MvpFirstSessionObjective?.AnalysisResearchProjectId);

        private PlayerResearchActionResult StartConfiguredPaidResearch(string projectId) =>
            FinishResearchAction(CreateProductionResearchActionHandler(projectId, paidStart: true)?.StartPaid() ??
                PlayerResearchActionHandler.UnavailableProject());

        public PlayerResearchActionResult ClaimConfiguredPlayerResearch() =>
            ClaimProductionResearch(RunSimulationConfig?.MvpFirstSessionObjective?.AnalysisResearchProjectId);

        private PlayerResearchActionResult FinishResearchAction(PlayerResearchActionResult result)
        {
            if (result.RecoveryRequired) ForegroundFault(result.PersistenceReason);
            RefreshOfflineSummaryLines();
            return result;
        }

        public PlayerResearchActionResult ApplyConfiguredPlayerResearchActiveTick(long elapsedSeconds)
        {
            PlayerResearchActionResult result = ApplyConfiguredPlayerResearchActiveTick(
                elapsedSeconds, persistTransition: true);
            RefreshOfflineSummaryLines();
            return result;
        }

        private PlayerResearchActionResult ApplyConfiguredPlayerResearchActiveTick(
            long elapsedSeconds, bool persistTransition)
        {
            return CreatePlayerResearchActionHandler(
                persistTransition ? (Action)SavePlayerResearchTransition : null)
                .ApplyActiveTick(elapsedSeconds);
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            if (StartsNative) NativeQuit.Begin();

            Logger = new SimpleLogger(includeTimestamps: true);
            Content = new ContentService();
            _sm = new AppStateMachine();

            if (overlay != null)
            {
                overlay.Bind(this);
            }
        }

        private void Start()
        {
#if UNITY_EDITOR
            editorRecoveryStartEntered = true;
#endif
            _sm.SetState(new BootState(this));
        }

        private void Update()
        {
            if (Native != null) UpdateNativePlay();
            if (TimeService != null)
            {
                if (TimeService.HasForegroundClock) UpdateForeground();
                else TimeService.Update(Time.deltaTime);
            }

            if (_sm != null)
            {
                _sm.Tick(Time.deltaTime);
            }
        }

        private void OnApplicationPause(bool pause)
        {
            foregroundApplicationPaused = pause;
            if (IsNativePlay) { ApplyNativePause(); return; }
            if (isActiveAndEnabled) ApplyPauseState(pause || !foregroundApplicationFocused);
        }

        private void OnApplicationQuit()
        {
            ApplyApplicationQuit();
        }

        public void ApplyApplicationQuit()
        {
            if (IsNativePlay) { QuitNativePlay(); return; }
            if (_explicitSaveDeleteQuiesced || SaveService == null || Save == null)
            {
                return;
            }

            FlushForeground(); SaveService.Save(Save, SaveReason.AppQuit);
            SaveLine = "Save: AppQuit";
        }

        public bool TryDeleteSaveFromDevPanel(out string banner)
        {
            banner = string.Empty;
            if (IsNativePlay)
            {
                bool started = StartNewNativeDungeon();
                banner = BannerMessage;
                return started;
            }
            if (SaveService == null) return false;
            bool quiesce = CanonicalMvpRouteProjection.IsCanonical(Save);
            bool deleted = SaveService.DeleteSave(out banner);
            if (quiesce) QuiesceAfterExplicitSaveDelete();
            SetBanner(banner);
            return deleted;
        }

        private void QuiesceAfterExplicitSaveDelete()
        {
            _explicitSaveDeleteQuiesced = true;
            if (SaveService != null) {
                SaveService.BeforeForegroundAction = null;
                SaveService.ForegroundCurrent = null;
                SaveService.CanonicalRuntimePublished -= ForegroundPublished;
            }
            ForegroundActivity = null;
            foregroundResumePending = false;
            if (TimeService != null)
            {
                TimeService.OnTick -= HandleSimulationTick;
                TimeService.OnTick -= HandleTickTelemetry;
                TimeService.AttachSave(null);
            }
            TimeService = null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            qualificationObservationOwner = null; qualificationClockControl = null;
#endif
            _structureSimulationPass = null;
            _runSimulationService = null;
            Save = null;
        }

        public void ApplyPauseState(bool pause)
        {
            if (_explicitSaveDeleteQuiesced || IsNativePlay) return;
            if (pause)
            {
                foregroundResumePending = false;
                PauseLine = "Pause: Paused";
                bool wasPaused = TimeService != null && TimeService.IsPaused;
                if (TimeService != null && !wasPaused)
                {
                    _resumeOfflineBoundaryPersisted = false;
                    TimeService.OnPause();
                }

                if (!wasPaused && SaveService != null && Save != null)
                {
                    bool saved = SaveService.Save(Save, SaveReason.AppPause);
                    _resumeOfflineBoundaryPersisted = _resumeOfflineBoundaryPersisted || saved;
                    SaveLine = "Save: AppPause";
                }
            }
            else
            {
                if (TimeService == null || !TimeService.IsPaused) return;
                if (Save?.timeProvenance?.Mode == TimeProvenance.PreciseMode || recoveryRuntimeInputs != null) {
                    string observedBanner = TimeService.OnResume();
                    if (!string.IsNullOrEmpty(observedBanner)) SetBanner(Content.GetString(observedBanner, observedBanner));
                    foregroundResumePending = false;
                    PauseLine = "Pause: Running";
                    FlushForeground();
                    return;
                }
                if (!FlushForeground()) { foregroundResumePending = true; return; }
                if (_resumeOfflineBoundaryPersisted && !TryApplyOfflinePassiveMana())
                {
                    PauseLine = "Pause: Paused";
                    return;
                }
                PauseLine = "Pause: Running";
                foregroundResumePending = false;
                _resumeOfflineBoundaryPersisted = false;
                if (TimeService != null)
                {
                    string bannerKey = TimeService.OnResume();
                    if (!string.IsNullOrEmpty(bannerKey))
                    {
                        string message = Content != null
                            ? Content.GetString(bannerKey, string.Empty)
                            : string.Empty;
                        if (!string.IsNullOrWhiteSpace(message) &&
                            !string.Equals(message, bannerKey, StringComparison.Ordinal))
                            SetBanner(message);
                    }
                }
            }
        }


        private void EnsureContentAssetsAssigned()
        {
#if UNITY_EDITOR
            System.Collections.Generic.List<string> assignedFields = new System.Collections.Generic.List<string>();

            contentBootstrapJson = EnsureEditorFallbackAsset(contentBootstrapJson, "contentBootstrapJson", "Assets/_Project/Data/Bootstrap/content_bootstrap.json", assignedFields);
            buildConfigJson = EnsureEditorFallbackAsset(buildConfigJson, "buildConfigJson", "Assets/_Project/Data/Bootstrap/build_config.json", assignedFields);
            schemaVersionsJson = EnsureEditorFallbackAsset(schemaVersionsJson, "schemaVersionsJson", "Assets/_Project/Data/Bootstrap/schema_versions.json", assignedFields);
            contentManifestJson = EnsureEditorFallbackAsset(contentManifestJson, "contentManifestJson", "Assets/_Project/Data/Bootstrap/content_manifest.json", assignedFields);
            devCommandsJson = EnsureEditorFallbackAsset(devCommandsJson, "devCommandsJson", "Assets/_Project/Data/Bootstrap/dev_commands.json", assignedFields);
            stringTableJson = EnsureEditorFallbackAsset(stringTableJson, "stringTableJson", "Assets/_Project/Data/Bootstrap/string_table_en.json", assignedFields);
            heatRuntimeJson = EnsureEditorFallbackAsset(heatRuntimeJson, "heatRuntimeJson", "Assets/_Project/Data/Bootstrap/heat_runtime.json", assignedFields);
            structureSimulationConfigJson = EnsureEditorFallbackAsset(structureSimulationConfigJson, "structureSimulationConfigJson", "Assets/_Project/Data/Bootstrap/structure_simulation_config.json", assignedFields);
            runSimulationConfigJson = EnsureEditorFallbackAsset(runSimulationConfigJson, "runSimulationConfigJson", "Assets/_Project/Data/Bootstrap/run_simulation_config.json", assignedFields);
            lootConfigJson = EnsureEditorFallbackAsset(lootConfigJson, "lootConfigJson", "Assets/_Project/Data/Bootstrap/loot_config.json", assignedFields);

            if (assignedFields.Count > 0)
            {
                _editorFallbackWarningLine = "WARNING: Editor fallback JSON in use (fields: " + string.Join(", ", assignedFields) + ")";
                Logger?.Warn(_editorFallbackWarningLine);
            }
            else
            {
                _editorFallbackWarningLine = string.Empty;
            }
#endif
        }

#if UNITY_EDITOR
        private TextAsset EnsureEditorFallbackAsset(
            TextAsset current,
            string fieldName,
            string path,
            System.Collections.Generic.List<string> assignedFields)
        {
            if (current != null)
            {
                return current;
            }

            TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            if (asset == null)
            {
                Logger?.Warn($"Editor fallback JSON asset not found for {fieldName} at path: {path}");
                return null;
            }

            assignedFields.Add(fieldName);
            return asset;
        }
#endif

        public bool InitializeServicesAndData()
        {
            EnsureContentAssetsAssigned();
            EnsureNativeAssetsAssigned();

            Content.LoadAll(
                contentBootstrapJson,
                buildConfigJson,
                schemaVersionsJson,
                contentManifestJson,
                devCommandsJson,
                stringTableJson,
                heatRuntimeJson,
                Logger,
                out string contentBanner
            );

            Content.LoadProductionSpatialContent(
                productionSpatialManifest,
                productionSpatialCatalog,
                productionSpatialLanguageTables,
                productionSpatialValidationLimits);

            ProductionSpatialContentWorkloadLimitParseResult spatialLimits =
                ProductionSpatialContentWorkloadLimitParser.Parse(productionSpatialValidationLimits);
            if (spatialLimits.Success && Content.ProductionSpatialContent != null)
                Content.LoadSpatialLayoutCompatibilityProfiles(spatialLayoutCompatibilityProfilesJson,
                    Content.ProductionSpatialContent, spatialLimits.Limits);

            SaveSpatialMigrationLimitsLoadResult saveLimits =
                SaveSpatialMigrationLimitsLoader.Load(saveSpatialMigrationLimitsJson);
            SaveSpatialMigrationLimits = saveLimits.Profile;
            if (!saveLimits.IsSuccess)
            {
                Logger.Error("GD66 save workload configuration unavailable: " + saveLimits.Reason);
                string key = Gd66MigrationReasonRegistry.PlayerLocalizationKey(saveLimits.Reason);
                SetBanner(Content.GetString(key, key));
                return false;
            }

            if (!string.IsNullOrEmpty(contentBanner))
            {
                SetBanner(contentBanner);
            }

            string contentVersion = Content.Bootstrap != null ? Content.Bootstrap.contentVersion : "0.0.0";

            string env = Content.BuildConfig != null ? Content.BuildConfig.environment : "unknown";
            BuildLine = $"Build: {Application.version}  Env: {env}";

            bool devFeatureFlagEnabled = Content.Bootstrap != null &&
                                         Content.Bootstrap.featureFlags != null &&
                                         Content.Bootstrap.featureFlags.enableDevPanel;
            DevPanelEnabled = DevelopmentDiagnosticsPolicy.AreDiagnosticsEnabled(
                DevelopmentDiagnosticsPolicy.IsCurrentBuildDevelopment(),
                devFeatureFlagEnabled);

            if (!BootstrapConfigValidationService.TryParseRunSimulationConfig(
                runSimulationConfigJson == null ? null : runSimulationConfigJson.text,
                out RunSimulationConfig parsedRunConfig))
            {
                string reason = "gd66.transaction.pinned_input_missing";
                SetBanner(Content.GetString(Gd66MigrationReasonRegistry.PlayerLocalizationKey(reason), reason));
                return false;
            }
            _offlineHeatConfiguration = parsedRunConfig;
            byte[] canonicalLegacyConfiguration =
                LegacyGameplayConfigurationContract.SerializeCanonical(parsedRunConfig);
            RoomContentPositionMigrationProfilesResult positionProfiles =
                RoomContentPositionMigrationProfiles.ParseAndValidateFrozen(
                    roomContentPositionMigrationProfilesJson == null ? null :
                        roomContentPositionMigrationProfilesJson.bytes,
                    spatialLimits.Limits, SaveSpatialMigrationLimits.Canonical.Serialized, true);
            if (!positionProfiles.Success)
            {
                string key = Gd66MigrationReasonRegistry.PlayerLocalizationKey("gd66.profile.invalid");
                SetBanner(Content.GetString(key, key));
                return false;
            }
            if (!RoomContentSpatialOccupancyAuthority.TryParse(
                    roomContentSpatialOccupancyJson == null ? null : roomContentSpatialOccupancyJson.bytes,
                    spatialLimits.Limits, parsedRunConfig,
                    out RoomContentSpatialOccupancySnapshot roomContentOccupancy))
            {
                string reason = RoomContentSpatialOccupancyAuthority.InvalidReason;
                SetBanner(Content.GetString(reason, reason));
                return false;
            }
            SaveConfig saveConfig = Content.BuildConfig != null ? Content.BuildConfig.save : null;
            if (StartsNative && !TryNativeSaveConfig(saveConfig, out saveConfig))
            {
                Logger.Error("Native start refused: " + NativePlay.NotAllowedReason);
                SetBanner(NativeMessage(NativePlay.NotAllowedReason));
                return false;
            }
#if UNITY_EDITOR
            if (StartsNative) System.IO.Directory.CreateDirectory(NativePlay.Folder);
#endif
            SaveService = new SaveService(Logger, saveConfig, StartsNative ? NativePlay.Folder : Application.persistentDataPath);
            // From here on nothing in the old save service writes, reads or deletes a save.
            if (StartsNative) SaveService.BeginNativePlay();
            SaveService.ConfigureCanonical(SaveSpatialMigrationLimits, Content.ProductionSpatialContent,
                Content.SpatialLayoutCompatibilityProfiles, parsedRunConfig,
                canonicalLegacyConfiguration, positionProfiles.Value, roomContentOccupancy);
            SaveService.ConfigureRunLoot(TryParseLootConfig(lootConfigJson != null ? lootConfigJson.text : null));
            StructuralContentRemovalPolicySnapshot removalPolicy = null;
            if (structuralContentRemovalPolicyJson != null)
                StructuralContentRemovalPolicyAuthority.TryParse(structuralContentRemovalPolicyJson.bytes,
                    out removalPolicy);
            SaveService.ConfigureStructuralRemovalPolicy(removalPolicy);
            var economyAsset = Resources.Load<TextAsset>("structural_economy");
            DungeonBuilder.M0.Economy.StructuralEconomySnapshot economy = null;
            ProductionSpatialContentSnapshot productionSpatialContent = Content?.ProductionSpatialContent;
            if (economyAsset != null && SaveSpatialMigrationLimits != null &&
                productionSpatialContent?.Catalog != null)
                DungeonBuilder.M0.Economy.StructuralEconomySnapshot.TryParse(economyAsset.bytes,
                    productionSpatialContent.Catalog, SaveSpatialMigrationLimits.Canonical, out economy);
            _structuralEconomy = economy;
            SaveService.ConfigureStructuralEconomy(economy);
            var acquisitionAsset = Resources.Load<TextAsset>("content_acquisition_economy");
            DungeonBuilder.M0.Economy.ContentAcquisitionEconomySnapshot acquisition = null;
            if (acquisitionAsset != null && SaveSpatialMigrationLimits != null)
                DungeonBuilder.M0.Economy.ContentAcquisitionEconomySnapshot.TryParse(acquisitionAsset.bytes,
                    economy, SaveSpatialMigrationLimits.Canonical, out acquisition);
            SaveService.ConfigureContentAcquisitionEconomy(acquisition);
            BasicBranchingResearchAuthority.TryParse(
                architectureResearchNodesJson, architectureResearchTablesJson,
                out BasicBranchingResearchSnapshot branchingResearch);
            SaveService.ConfigureBasicBranchingResearch(branchingResearch);
            TextAsset floorConstructionAsset = Resources.Load<TextAsset>(
                FloorConstructionProfileSnapshot.ProductionResourcePath);
            FloorConstructionProfileSnapshot.TryParse(floorConstructionAsset,
                productionSpatialContent, SaveSpatialMigrationLimits.Canonical,
                out FloorConstructionProfileSnapshot floorConstructionProfiles);
            FloorConstructionResearchAuthority.TryParse(architectureResearchNodesJson,
                architectureResearchTablesJson, SaveSpatialMigrationLimits.Canonical,
                out FloorConstructionResearchSnapshot floorConstructionResearch);
            SaveService.ConfigureFloorConstruction(floorConstructionProfiles, floorConstructionResearch);
            if (Content.ProductionSpatialContent == null)
            {
                if (StartsNative) { SetBanner(NativeMessage(NativePlay.NotOpenedReason)); return false; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                SaveService.LoadOrCreate(contentVersion, out string invalidSpatialSaveBanner);
                if (!string.IsNullOrEmpty(invalidSpatialSaveBanner))
                    SetBanner(Content.GetString(invalidSpatialSaveBanner, invalidSpatialSaveBanner));
#endif
                return false;
            }
            if (UsesAtomicRecoveryRuntime ? !TryConfigureRecoveryRuntime(spatialLimits.Limits) : !TryConfigureCanonicalPassiveMana())
                return false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // The start of the old system, for its own tests only.
            if (!StartsNative) return StartOldPlay(contentVersion);
#endif
            return StartNativePlay(acquisition, removalPolicy, floorConstructionAsset);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private bool StartOldPlay(string contentVersion)
        {
            SaveService.CanonicalRuntimePublished += PublishCanonicalRuntime;
            SaveData loaded = SaveService.LoadOrCreate(contentVersion, out string saveBanner);
#if DUNGEON_LORD_H2_QUALIFICATION && DEVELOPMENT_BUILD
            if (loaded != null && H2PlayerQualification.UseStationaryClock)
                H2PlayerQualification.Loaded(SaveService.CanonicalSession?.GetCurrentBytes());
#endif
            return CompleteLoadedBoot(loaded, saveBanner);
        }
#endif

        private bool CompleteLoadedBoot(SaveData loaded, string saveBanner)
        {
            Save = loaded;
            if (Save == null)
            {
                if (!string.IsNullOrEmpty(saveBanner)) SetBanner(Content.GetString(saveBanner, saveBanner));
                return false;
            }
            if (UsesAtomicRecoveryRuntime) {
                TimeService.BindLoadedForegroundHorizon(Save.livingDungeon?.Scheduler?.AcceptedThrough ?? -1);
                TimeService.AttachSave(Save);
                if (Save.timeProvenance.Episode != null || !SaveService.LastLoadCreatedNative) {
                    SaveService.BeginCanonicalRecovery(Save);
                    bootRecoveryPending = true; bootRecoveryBanner = saveBanner;
                    return false;
                }
                if (TimeService.HasDeferredRecovery) {
                    bootRecoveryPending = true; bootRecoveryBanner = saveBanner;
                    return false;
                }
            }
            else if (!TryApplyOfflinePassiveMana())
            {
                string key = OfflinePassiveManaPresenter.PersistenceFailureReasonKey;
                SetBanner(Content.GetString(key, key));
                return false;
            }
            return CompleteSuccessfulBoot(Save, saveBanner);
        }

        private bool CompleteSuccessfulBoot(SaveData validatedSave, string saveBanner)
        {
            if (IsNativePlay || _explicitSaveDeleteQuiesced || validatedSave == null ||
                !CanonicalMvpRouteProjection.IsCanonical(validatedSave) ||
                _passiveManaService == null || _activePlaySaveScheduler == null ||
                _configuredSimulationTickSeconds <= 0)
                return false;
            Save = validatedSave;
            _offlineSummaryResolver = new OfflineSummaryResolver(new SystemTimeSource());
            CaptureOfflineSummaryDiagnostics();
            RefreshOfflineSummaryLines();

            if (!string.IsNullOrEmpty(saveBanner))
            {
                SetBanner(Content.GetString(saveBanner, saveBanner));
            }

            int tickSeconds = _configuredSimulationTickSeconds;
            int skewSeconds = (Content.Bootstrap != null && Content.Bootstrap.timeRules != null)
                ? Content.Bootstrap.timeRules.detectClockSkewSeconds
                : 300;

            if (TimeService != null && !UsesAtomicRecoveryRuntime) return false;
            if (TimeService == null) {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var qualificationClock = LivingDungeonForegroundDevelopmentSmoke.ReopenClock(
                Environment.GetCommandLineArgs(), Application.productName, SaveService.SavePath);
            qualificationClockControl = qualificationClock?.Target as PreboundForegroundQualificationClock;
            TimeService = qualificationClock == null ? new TimeService(Logger, tickSeconds, skewSeconds) :
                new TimeService(Logger, tickSeconds, skewSeconds, new SystemTimeSource(), qualificationClock);
            qualificationObservationOwner = TimeService;
#else
            TimeService = new TimeService(Logger, tickSeconds, skewSeconds);
#endif
            }
            TimeService.AttachSave(Save);
            TimeService.OnTick += HandleSimulationTick;
            TimeService.OnTick += HandleTickTelemetry;

            Telemetry = new TelemetryService(Logger);
            Kpi = new KpiService();

            CurrentHeat = 0d;
            HeatDecayPerTick = Content != null && Content.HeatRuntime != null
                ? System.Math.Max(0d, Content.HeatRuntime.decayPerTick)
                : 0.1d;

            Save.lastKnownAppState = "Boot";
            CurrentHeat = Save.structureRuntime != null ? Save.structureRuntime.Heat : 0d;
            _selectedFloorIndex = 0;
            _selectedSlotIndex = 0;
            InitializeStructureSimulationPass();
            InitializeRunSimulationService();
            if (UsesAtomicRecoveryRuntime) InitializeForeground();
            SaveService.Save(Save, SaveReason.Boot);
            if (!UsesAtomicRecoveryRuntime) InitializeForeground();
            overlay?.RefreshStructuralConstructionAuthority();
            SaveLine = "Save: Boot";

            Logger.Info("M0 init complete.");
            RefreshDashboardState();
            RefreshStructureRuntimeLines();
            RefreshRunLine();
            return true;
        }

#if UNITY_EDITOR
        internal void AttachSaveServiceForTests(SaveService service)
        {
            if (SaveService != null) SaveService.CanonicalRuntimePublished -= PublishCanonicalRuntime;
            SaveService = service;
            if (SaveService != null) SaveService.CanonicalRuntimePublished += PublishCanonicalRuntime;
        }

        internal bool CompleteSuccessfulBootForTests(SaveData validatedSave, bool enterHome)
        {
            bool completed = CompleteSuccessfulBoot(validatedSave, string.Empty);
            if (completed && enterHome) GoHomeStub();
            return completed;
        }

        internal bool GameplayServicesInitializedForTests => TimeService != null &&
            _structureSimulationPass != null && _runSimulationService != null &&
            _passiveManaService != null && _activePlaySaveScheduler != null;
        internal bool ExplicitSaveDeleteQuiescedForTests => _explicitSaveDeleteQuiesced;

        internal bool ConfigureCanonicalPassiveManaForTests(
            PassiveOnlineManaConfigurationSnapshot passiveMana,
            StructuralEconomySnapshot structuralEconomy,
            CanonicalSpatialSaveWorkloadLimits spatialLimits,
            int tickSeconds,
            int activeSaveIntervalSeconds)
        {
            try
            {
                ConfigureCanonicalPassiveMana(passiveMana, structuralEconomy, spatialLimits,
                    tickSeconds, activeSaveIntervalSeconds);
                return true;
            }
            catch
            {
                return false;
            }
        }
#endif

        private bool TryConfigureCanonicalPassiveMana()
        {
            TextAsset asset = Resources.Load<TextAsset>(
                PassiveOnlineManaConfigurationSnapshot.ProductionResourcePath);
            ContentBootstrap bootstrap = Content?.Bootstrap;
            TimeRules timeRules = bootstrap?.timeRules;
            PassiveOnlineManaConfigurationLoadResult loaded =
                PassiveOnlineManaConfigurationSnapshot.Load(asset != null ? asset.bytes : null,
                    SaveSpatialMigrationLimits != null
                        ? SaveSpatialMigrationLimits.Canonical
                        : default(CanonicalSpatialSerializationLimits));
            if (!loaded.IsSuccess || _structuralEconomy == null ||
                bootstrap == null || bootstrap.tickSeconds <= 0 ||
                timeRules == null || timeRules.activeSaveIntervalSeconds <= 0)
            {
                string key = PassiveOnlineManaConfigurationSnapshot.ConfigurationUnavailableKey;
                SetBanner(Content != null ? Content.GetString(key, string.Empty) : string.Empty);
                return false;
            }

            ConfigureCanonicalPassiveMana(loaded.Value, _structuralEconomy,
                SaveSpatialMigrationLimits.Canonical.Spatial, bootstrap.tickSeconds,
                timeRules.activeSaveIntervalSeconds);
            return true;
        }

        private void ConfigureCanonicalPassiveMana(
            PassiveOnlineManaConfigurationSnapshot passiveMana,
            StructuralEconomySnapshot structuralEconomy,
            CanonicalSpatialSaveWorkloadLimits spatialLimits,
            int tickSeconds,
            int activeSaveIntervalSeconds)
        {
            _passiveManaConfiguration = passiveMana ??
                throw new ArgumentNullException(nameof(passiveMana));
            _structuralEconomy = structuralEconomy ??
                throw new ArgumentNullException(nameof(structuralEconomy));
            _configuredSimulationTickSeconds = tickSeconds;
            _passiveManaService = new CanonicalPassiveManaService(_passiveManaConfiguration,
                _structuralEconomy, new FormulaEngine(), spatialLimits, tickSeconds);
            _offlinePassiveManaService = new CanonicalOfflinePassiveManaService(
                _passiveManaConfiguration, _passiveManaService);
            _activePlaySaveScheduler = new ActivePlaySaveScheduler(tickSeconds,
                activeSaveIntervalSeconds);
        }

#if UNITY_EDITOR
        internal void SetOfflineTimeSourceForTests(ITimeSource timeSource) =>
            _offlineTimeSource = timeSource ?? throw new ArgumentNullException(nameof(timeSource));

        internal void SetOfflineHeatConfigurationForTests(RunSimulationConfig configuration) =>
            _offlineHeatConfiguration = configuration;

        internal OfflinePassiveManaResult LatestOfflinePassiveManaResultForTests =>
            _latestOfflinePassiveManaResult;

        internal bool TryApplyOfflinePassiveManaForTests() => TryApplyOfflinePassiveMana();
#endif

        private bool TryApplyOfflinePassiveMana()
        {
            if (Save != null && !CanonicalMvpRouteProjection.IsCanonical(Save))
                return true;
            if (Save == null || _offlinePassiveManaService == null ||
                _offlineHeatConfiguration == null || SaveService == null)
                return false;
            long observedNow = _offlineTimeSource.UtcNowUnixSeconds();
            OfflinePassiveManaResult calculated = _offlinePassiveManaService.Resolve(
                Save, _offlineHeatConfiguration, observedNow);
            _latestOfflinePassiveManaResult = calculated.PersistenceRequired
                ? SaveService.CommitOfflinePassiveMana(Save, calculated)
                : calculated;
            RefreshOfflinePassiveManaLine();
            return !_latestOfflinePassiveManaResult.PersistenceRequired ||
                _latestOfflinePassiveManaResult.Persisted;
        }

        private void InitializeStructureSimulationPass()
        {
            _structureSimulationPass = null;
            string json = structureSimulationConfigJson != null ? structureSimulationConfigJson.text : string.Empty;
            if (!TryCreateStructureSimulationPass(_heatSystem, json, out _structureSimulationPass))
            {
                SetBanner(Content.GetString("ui.banner.structure_sim_config_missing", "ui.banner.structure_sim_config_missing"));
                return;
            }

            if (Save?.structureRuntime != null)
            {
                _structureSimulationPass.NormalizeRuntimeFlags(Save.structureRuntime);
            }
        }

        private void PublishCanonicalRuntime(SaveData published)
        {
            if (published == null || _explicitSaveDeleteQuiesced) return;
            // Durable readback replaces SaveData. Retain same-session transient evidence by run identity;
            // never reconstruct a historical roster from current tuning or serialize individual members.
            RunTransientEvidence.Retain(Save, published);
            Save = published;
            CurrentHeat = Save.structureRuntime?.Heat ?? 0d;
            StructuralConstructionPreview = null;
            StructuralRenovationPreview = null;
            StructuralDeletionPreview = null;
            OptionalBranchPreview = null;
            FloorConstructionPreview = null;
            StructuralConstructionReasonKey = string.Empty;
            overlay?.SynchronizeStructuralConstructionPublication();
            TimeService?.AttachSave(Save);
            RefreshDashboardState();
            RefreshStructureRuntimeLines();
            RefreshOfflinePassiveManaLine();
            RefreshRunLine();
        }

        public StructuralEditPreview PreviewStructuralConstruction(
            StructuralConstructionRequest request)
        {
            StructuralConstructionPreview = _explicitSaveDeleteQuiesced || SaveService == null ||
                Save == null || SelectedCanonicalFloor == null
                ? StructuralEditService.InvalidPreview(
                    StructuralEditService.InvalidContextReason, request)
                : SaveService.PreviewStructuralConstruction(request);
            StructuralConstructionReasonKey = StructuralConstructionPreview.IsValid
                ? string.Empty
                : StructuralConstructionPreview.ReasonCodes.FirstOrDefault() ??
                    StructuralEditService.InvalidContextReason;
            return StructuralConstructionPreview;
        }

        public DetachedCanonicalWriteResult CommitStructuralConstruction()
        {
            if (StructuralConstructionPreview == null)
                return StructuralCommitFailure(StructuralEditService.InvalidContextReason);
            if (!StructuralConstructionPreview.IsValid)
                return StructuralCommitFailure(
                    StructuralConstructionPreview.ReasonCodes?.FirstOrDefault() ??
                    StructuralEditService.InvalidContextReason);
            if (_explicitSaveDeleteQuiesced || SaveService == null || Save == null)
                return StructuralCommitFailure(StructuralEditService.InvalidContextReason);
            DetachedCanonicalWriteResult result = SaveService.ExecuteCanonicalMutation(
                Save, DetachedCanonicalMutationRequest.Construct(StructuralConstructionPreview));
            if (!result.IsSuccess)
                StructuralConstructionReasonKey = string.IsNullOrEmpty(result.Reason)
                    ? StructuralEditService.InvalidContextReason : result.Reason;
            return result;
        }

        public void InvalidateStructuralConstructionPreview()
        {
            StructuralConstructionPreview = null;
            StructuralConstructionReasonKey = string.Empty;
        }

        public StructuralEditPreview PreviewStructuralMovement(StructuralMovementRequest request)
        {
            StructuralRenovationPreview = CanPreviewStructuralRenovation()
                ? SaveService.PreviewStructuralMovement(request)
                : StructuralRenovationService.InvalidMovement(StructuralEditService.InvalidContextReason, request);
            StructuralConstructionReasonKey = StructuralRenovationPreview.IsValid ? string.Empty :
                StructuralRenovationPreview.ReasonCodes.FirstOrDefault() ?? StructuralEditService.InvalidContextReason;
            return StructuralRenovationPreview;
        }

        public StructuralEditPreview PreviewStructuralReplacement(StructuralReplacementRequest request)
        {
            StructuralRenovationPreview = CanPreviewStructuralRenovation()
                ? SaveService.PreviewStructuralReplacement(request)
                : StructuralRenovationService.InvalidReplacement(StructuralEditService.InvalidContextReason, request);
            StructuralConstructionReasonKey = StructuralRenovationPreview.IsValid ? string.Empty :
                StructuralRenovationPreview.ReasonCodes.FirstOrDefault() ?? StructuralEditService.InvalidContextReason;
            return StructuralRenovationPreview;
        }

        public DetachedCanonicalWriteResult CommitStructuralRenovation()
        {
            if (StructuralRenovationPreview == null || !StructuralRenovationPreview.IsValid ||
                !CanPreviewStructuralRenovation())
                return StructuralCommitFailure(StructuralRenovationPreview?.ReasonCodes?.FirstOrDefault() ??
                    StructuralEditService.InvalidContextReason);
            DetachedCanonicalMutationRequest request = StructuralRenovationPreview.Operation == StructuralEditOperation.Movement
                ? DetachedCanonicalMutationRequest.Move(StructuralRenovationPreview)
                : DetachedCanonicalMutationRequest.Replace(StructuralRenovationPreview);
            DetachedCanonicalWriteResult result = SaveService.ExecuteCanonicalMutation(Save, request);
            if (!result.IsSuccess) StructuralConstructionReasonKey = string.IsNullOrEmpty(result.Reason)
                ? StructuralEditService.InvalidContextReason : result.Reason;
            return result;
        }

        public void InvalidateStructuralRenovationPreview()
        {
            StructuralRenovationPreview = null;
            StructuralConstructionReasonKey = string.Empty;
        }

        public StructuralEditPreview PreviewStructuralDeletion(StructuralDeletionRequest request)
        {
            StructuralDeletionPreview = CanPreviewStructuralRenovation()
                ? SaveService.PreviewStructuralDeletion(request)
                : StructuralDeletionService.Invalid(StructuralEditService.InvalidContextReason, request);
            StructuralConstructionReasonKey = StructuralDeletionPreview.IsValid ? string.Empty :
                StructuralDeletionPreview.ReasonCodes.FirstOrDefault() ?? StructuralEditService.InvalidContextReason;
            return StructuralDeletionPreview;
        }

        public DetachedCanonicalWriteResult CommitStructuralDeletion()
        {
            if (StructuralDeletionPreview == null || !StructuralDeletionPreview.IsValid ||
                !CanPreviewStructuralRenovation())
                return StructuralCommitFailure(StructuralDeletionPreview?.ReasonCodes?.FirstOrDefault() ??
                    StructuralEditService.InvalidContextReason);
            DetachedCanonicalWriteResult result = SaveService.ExecuteCanonicalMutation(Save,
                DetachedCanonicalMutationRequest.Delete(StructuralDeletionPreview));
            if (!result.IsSuccess) StructuralConstructionReasonKey = result.Reason ??
                StructuralEditService.InvalidContextReason;
            return result;
        }

        public void InvalidateStructuralDeletionPreview()
        { StructuralDeletionPreview = null; StructuralConstructionReasonKey = string.Empty; }

        public OptionalBranchEditPreview PreviewOptionalBranchConstruction(
            OptionalBranchConstructionRequest request)
        {
            OptionalBranchPreview = CanPreviewStructuralRenovation()
                ? SaveService.PreviewOptionalBranchConstruction(request, Save.completedResearch, Save)
                : OptionalBranchStructuralEditService.InvalidConstruction(
                    OptionalBranchStructuralEditService.InvalidContextReason, request);
            StructuralConstructionReasonKey = OptionalBranchPreview.IsCommittable ? string.Empty :
                OptionalBranchPreview.Economy?.Reason ?? OptionalBranchPreview.ReasonCodes.FirstOrDefault() ??
                    OptionalBranchStructuralEditService.InvalidContextReason;
            return OptionalBranchPreview;
        }

        public OptionalBranchEditPreview PreviewOptionalBranchRemoval(OptionalBranchRemovalRequest request)
        {
            OptionalBranchPreview = CanPreviewStructuralRenovation()
                ? SaveService.PreviewOptionalBranchRemoval(request, Save)
                : OptionalBranchStructuralEditService.InvalidRemoval(
                    OptionalBranchStructuralEditService.InvalidContextReason, request);
            StructuralConstructionReasonKey = OptionalBranchPreview.IsCommittable ? string.Empty :
                OptionalBranchPreview.Economy?.Reason ?? OptionalBranchPreview.ReasonCodes.FirstOrDefault() ??
                    OptionalBranchStructuralEditService.InvalidContextReason;
            return OptionalBranchPreview;
        }

        public DetachedCanonicalWriteResult CommitOptionalBranchEdit()
        {
            if (OptionalBranchPreview == null || !OptionalBranchPreview.IsCommittable ||
                !CanPreviewStructuralRenovation())
                return StructuralCommitFailure(OptionalBranchPreview?.Economy?.Reason ??
                    OptionalBranchPreview?.ReasonCodes?.FirstOrDefault() ??
                    OptionalBranchStructuralEditService.InvalidContextReason);
            DetachedCanonicalMutationRequest request = OptionalBranchPreview.Operation ==
                OptionalBranchEditOperation.Construction
                ? DetachedCanonicalMutationRequest.ConstructBranch(OptionalBranchPreview)
                : DetachedCanonicalMutationRequest.RemoveBranch(OptionalBranchPreview);
            DetachedCanonicalWriteResult result = SaveService.ExecuteCanonicalMutation(Save, request);
            if (!result.IsSuccess) StructuralConstructionReasonKey = result.Reason ??
                OptionalBranchStructuralEditService.InvalidContextReason;
            return result;
        }

        public void InvalidateOptionalBranchPreview()
        { OptionalBranchPreview = null; StructuralConstructionReasonKey = string.Empty; }

        public GateEvaluationResult DungeonDraftPurchaseEligibility() => _restrictedActionGate.Evaluate(
            new GateEvaluationInput(RestrictedActionType.Purchase, IsOnline, VerificationPending));
        public DetachedCanonicalWriteResult CommitProductionDungeonDraft(TransactionalDungeonDraft draft) =>
            SaveService.CommitDungeonDraft(Save, draft, new GateEvaluationInput(RestrictedActionType.Purchase, IsOnline, VerificationPending));
        internal DetachedCanonicalWriteResult AdvanceProductionMonster(MonsterDraftIntent intent, double quotedCost,
            long quotedReserve) => SaveService.AdvanceMonsterImmediately(Save, intent, quotedCost, quotedReserve,
                () => new GateEvaluationInput(RestrictedActionType.Purchase, IsOnline, VerificationPending));

        public DetachedCanonicalWriteResult AcquireCorridorContent(string categoryId, string optionId,
            string floorInstanceId, string optionalBranchId, TileCoordinate tile)
        {
            if (SaveService == null || Save == null)
                return StructuralCommitFailure(OptionalBranchStructuralEditService.InvalidContextReason);
            if (Save.structureRuntime?.PlacementLocked == true)
                return StructuralCommitFailure("ui.banner.place_blocked_heat_crisis");
            GateEvaluationResult gate = _restrictedActionGate.Evaluate(
                new GateEvaluationInput(RestrictedActionType.Purchase, IsOnline, VerificationPending));
            if (!gate.Allowed) return StructuralCommitFailure(gate.MessageKey);
            return SaveService.ExecuteCanonicalMutation(Save, DetachedCanonicalMutationRequest.PlaceCorridor(
                categoryId, optionId, floorInstanceId, optionalBranchId, tile));
        }

        public DetachedCanonicalWriteResult RedeployCorridorContent(string assignmentId,
            string floorInstanceId, string optionalBranchId, TileCoordinate tile)
        {
            if (SaveService == null || Save == null)
                return StructuralCommitFailure(OptionalBranchStructuralEditService.InvalidContextReason);
            if (Save.structureRuntime?.PlacementLocked == true)
                return StructuralCommitFailure("ui.banner.place_blocked_heat_crisis");
            return SaveService.ExecuteCanonicalMutation(Save, DetachedCanonicalMutationRequest.RedeployCorridor(
                assignmentId, floorInstanceId, optionalBranchId, tile));
        }

        public DetachedCanonicalWriteResult UnassignCorridorContent(string assignmentId)
        {
            if (SaveService == null || Save == null)
                return StructuralCommitFailure(OptionalBranchStructuralEditService.InvalidContextReason);
            if (Save.structureRuntime?.PlacementLocked == true)
                return StructuralCommitFailure("ui.banner.place_blocked_heat_crisis");
            return SaveService.ExecuteCanonicalMutation(Save,
                DetachedCanonicalMutationRequest.Unassign(assignmentId, SelectedCanonicalFloorInstanceId));
        }

        public bool SetBasicBranchingCompletionForQa(bool completed)
        {
            if (Save == null || SaveService == null || !CanonicalMvpRouteProjection.IsCanonical(Save))
                return false;
            CompletedResearchState previous = Save.completedResearch;
            string[] current = previous?.ProjectIds ?? Array.Empty<string>();
            string[] updated = completed
                ? current.Concat(new[] { BasicBranchingResearchAuthority.ResearchId })
                    .Distinct(StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal).ToArray()
                : current.Where(value => !string.Equals(value,
                    BasicBranchingResearchAuthority.ResearchId, StringComparison.Ordinal)).ToArray();
            Save.completedResearch = new CompletedResearchState
            {
                ProjectIds = updated,
                LastCompletedProjectId = completed ? BasicBranchingResearchAuthority.ResearchId :
                    (previous?.LastCompletedProjectId == BasicBranchingResearchAuthority.ResearchId
                        ? updated.LastOrDefault() : previous?.LastCompletedProjectId),
                LastCompletionRuleSourceId = completed ? "qa.phase5a.basic_branching" :
                    (previous?.LastCompletedProjectId == BasicBranchingResearchAuthority.ResearchId
                        ? null : previous?.LastCompletionRuleSourceId)
            };
            if (SaveService.Save(Save, SaveReason.ManualDev)) return true;
            Save.completedResearch = previous;
            return false;
        }

        private bool CanPreviewStructuralRenovation()
        {
            return !_explicitSaveDeleteQuiesced && SaveService != null && Save != null &&
                Save.validatedCanonicalSpatialState != null && SelectedCanonicalFloor != null;
        }

        public void CycleSelectedCanonicalFloor()
        {
            SavedSpatialFloor[] floors = (Save?.validatedCanonicalSpatialState?.Floors ??
                Array.Empty<SavedSpatialFloor>()).Where(value => value != null)
                .OrderBy(value => value.FloorIndex).ThenBy(value => value.FloorInstanceId,
                    StringComparer.Ordinal).ToArray();
            if (floors.Length == 0) return;
            int current = Array.FindIndex(floors, value => value.FloorInstanceId == SelectedCanonicalFloorInstanceId);
            _selectedCanonicalFloorInstanceId = floors[(current + 1 + floors.Length) % floors.Length].FloorInstanceId;
            _selectedCanonicalRoomInstanceId = null;
            InvalidateStructuralConstructionPreview();
            InvalidateStructuralRenovationPreview();
            InvalidateStructuralDeletionPreview();
            InvalidateOptionalBranchPreview();
            overlay?.RefreshStructuralConstructionAuthority();
        }

        public DetachedCanonicalWriteResult CommitFloorLifecycle(FloorLifecycleAction action)
        {
            if (_explicitSaveDeleteQuiesced || SaveService == null || Save == null)
                return StructuralCommitFailure("floor.lifecycle.invalid_state");
            var result = SaveService.CommitFloorLifecycle(Save, action, SelectedCanonicalFloorInstanceId);
            if (!result.IsSuccess) StructuralConstructionReasonKey = result.Reason;
            overlay?.RefreshStructuralConstructionAuthority();
            return result;
        }

        public FloorConstructionPreview PreviewFloorConstruction()
        {
            FloorConstructionPreview = _explicitSaveDeleteQuiesced || SaveService == null || Save == null
                ? new FloorConstructionPreview { Reason = FloorConstructionService.InvalidContextReason }
                : SaveService.PreviewFloorConstruction(Save);
            return FloorConstructionPreview;
        }

        public DetachedCanonicalWriteResult CommitFloorConstruction()
        {
            if (FloorConstructionPreview?.IsCommittable != true || SaveService == null || Save == null)
                return StructuralCommitFailure(FloorConstructionPreview?.Reason ??
                    FloorConstructionService.InvalidContextReason);
            DetachedCanonicalWriteResult result = SaveService.CommitFloorConstruction(Save,
                FloorConstructionPreview);
            if (!result.IsSuccess) StructuralConstructionReasonKey = result.Reason ??
                FloorConstructionService.InvalidContextReason;
            return result;
        }

        private DetachedCanonicalWriteResult StructuralCommitFailure(string reason)
        {
            StructuralConstructionReasonKey = reason;
            return new DetachedCanonicalWriteResult(false, reason, false, false,
                null, null, null, null);
        }

        private void InitializeRunSimulationService()
        {
            _runSimulationService = null;
            if (recoveryRuntimeInputs != null) {
                _runSimulationService = new RunSimulationService(recoveryRuntimeInputs.Configuration, recoveryRuntimeInputs.Loot);
                return;
            }
            string json = runSimulationConfigJson != null ? runSimulationConfigJson.text : string.Empty;
            string lootJson = lootConfigJson != null ? lootConfigJson.text : string.Empty;
            if (!TryCreateRunSimulationService(json, lootJson, out _runSimulationService))
            {
                SetBanner(Content.GetString("ui.banner.run_sim_failed", "ui.banner.run_sim_failed"));
            }
        }

        internal static bool TryCreateRunSimulationService(string configJson, string lootConfigJson, out RunSimulationService service)
        {
            return BootstrapConfigValidationService.TryCreateRunSimulationService(configJson, lootConfigJson, out service);
        }

        internal static LootConfig TryParseLootConfig(string lootConfigJson)
        {
            return BootstrapConfigValidationService.TryParseLootConfig(lootConfigJson);
        }

        internal static bool IsValidRunSimulationConfig(RunSimulationConfig config)
        {
            return BootstrapConfigValidationService.IsValidRunSimulationConfig(config);
        }

        internal static bool TryCreateStructureSimulationPass(
            IHeatSystem heatSystem,
            string configJson,
            out StructureSimulationPass pass)
        {
            return BootstrapConfigValidationService.TryCreateStructureSimulationPass(heatSystem, configJson, out pass);
        }

        internal static bool IsValidStructureSimulationConfig(StructureSimulationConfig config)
        {
            return BootstrapConfigValidationService.IsValidStructureSimulationConfig(config);
        }

        public void GoHomeStub()
        {
            _sm.SetState(new HomeStubState(this));
        }

        public bool TryRepairMigrationBlockedNarrowHall()
        {
            if (SaveService == null || !SaveService.NarrowHallRepairAvailable) return false;
            string preRepairBlockedBanner = BannerMessage;
            string contentVersion = Content?.Bootstrap?.contentVersion ?? "0.0.0";
            SaveData repaired = SaveService.RepairNarrowHallToBasicAndRetry(contentVersion,
                out string bannerKey);
            if (repaired == null)
            {
                if (!string.IsNullOrEmpty(bannerKey))
                    SetBanner(Content.GetString(bannerKey, bannerKey));
                return false;
            }
            // A repaired legacy save must cross the same recovery barrier as an
            // ordinary load. Accept the repair while the existing coordinator
            // completes its episode; only FinishRecoveryBoot may enter Home.
            bool completed = CompleteLoadedBoot(repaired, bannerKey);
            if (!completed && !bootRecoveryPending) return false;
            if (string.IsNullOrEmpty(bannerKey) && string.Equals(
                    BannerMessage, preRepairBlockedBanner, System.StringComparison.Ordinal))
                SetBanner(string.Empty);
            if (completed) GoHomeStub();
            return true;
        }

        public void SetBanner(string message)
        {
            string baseMessage = message ?? string.Empty;
#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(_editorFallbackWarningLine))
            {
                if (string.IsNullOrEmpty(baseMessage))
                {
                    BannerMessage = _editorFallbackWarningLine;
                    return;
                }

                if (baseMessage.StartsWith(_editorFallbackWarningLine + "\n", System.StringComparison.Ordinal) ||
                    string.Equals(baseMessage, _editorFallbackWarningLine, System.StringComparison.Ordinal))
                {
                    BannerMessage = baseMessage;
                    return;
                }

                BannerMessage = _editorFallbackWarningLine + "\n" + baseMessage;
                return;
            }
#endif
            BannerMessage = baseMessage;
        }

        public void SetOnline(bool isOnline)
        {
            IsOnline = isOnline;
            RefreshDashboardState();
        }

        public void SetVerificationPending(bool pending)
        {
            VerificationPending = pending;
            Telemetry?.Track("verification_pending_state_changed", $"{{\"pending\":{pending.ToString().ToLowerInvariant()}}}");
            RefreshDashboardState();
        }

        public void RefreshDashboardState()
        {
            PendingStateLine = VerificationPending ? "Pending: Verification" : "Pending: None";

            GateEvaluationResult result = _restrictedActionGate.Evaluate(
                new GateEvaluationInput(RestrictedActionType.ResearchComplete, IsOnline, VerificationPending)
            );

            string gateMessage = Content != null
                ? Content.GetString(result.MessageKey, result.MessageKey)
                : result.MessageKey;

            GateStatusLine = result.Allowed ? $"Gate: OK ({gateMessage})" : $"Gate: Blocked ({gateMessage})";
            Kpi?.RecordGateEvaluation(result.Allowed);

            KpiSnapshot snap = Kpi != null ? Kpi.Snapshot() : new KpiSnapshot(0, 0, 0);
            KpiLine = $"KPI: avgMana/tick={snap.AverageManaPerTick:0.00}, blockedGates={snap.BlockedGateCount}/{snap.TotalGateEvaluations}";
        }

        public void TrackResearchOutcome(string outcome)
        {
            string safeOutcome = string.IsNullOrEmpty(outcome) ? "unknown" : outcome;
            Telemetry?.Track("research_outcome", $"{{\"outcome\":\"{safeOutcome}\"}}");
        }

        public void TrackManaGenerated(double generatedMana)
        {
            Kpi?.RecordManaTick(generatedMana);
            Telemetry?.Track("mana_generated", $"{{\"amount\":{generatedMana:0.###}}}");
            KpiSnapshot snap = Kpi != null ? Kpi.Snapshot() : new KpiSnapshot(0, 0, 0);
            KpiLine = $"KPI: avgMana/tick={snap.AverageManaPerTick:0.00}, blockedGates={snap.BlockedGateCount}/{snap.TotalGateEvaluations}";
        }

        public bool TrySetQaManaFromDevPanel(bool fillToCapacity)
        {
            string key = StructuralEditService.InvalidContextReason;
            bool success = false;
            if (DevPanelEnabled && ProductionSpatialContent != null && !_explicitSaveDeleteQuiesced &&
                SaveService != null && Save?.validatedCanonicalSpatialState != null)
            {
                var result = SaveService.SetQaMana(Save, fillToCapacity);
                success = result.IsSuccess;
                key = success
                    ? (fillToCapacity ? "ui.banner.qa_mana_filled" : "ui.banner.qa_mana_cleared")
                    : Gd66MigrationReasonRegistry.RequiresPlayerMessage(result.Reason)
                        ? Gd66MigrationReasonRegistry.PlayerLocalizationKey(result.Reason) : result.Reason;
            }
            string fallback = Content?.GetString(StructuralEditService.InvalidContextReason, string.Empty) ?? string.Empty;
            SetBanner(Content?.GetString(key, fallback) ?? fallback);
            overlay?.RefreshOverlayText();
            return success;
        }

        public void ApplyHeatDelta(double delta)
        {
            HeatResult result = _heatSystem.ApplyEvent(new HeatEventInput(
                Save != null ? Save.totalTicks : 0,
                CurrentHeat,
                delta
            ));

            CurrentHeat = result.NewHeat;
            HeatLine = $"Heat: {CurrentHeat:0.00}";
            Telemetry?.Track("heat_event_applied", $"{{\"delta\":{delta:0.###},\"heat\":{CurrentHeat:0.###}}}");
            if (Save != null && Save.structureRuntime != null)
            {
                Save.structureRuntime.Heat = CurrentHeat;
            }

            RefreshCurrentHeatTierLine();
        }

        public void SelectNextSlot()
        {
            if (Save?.dungeonLayout == null || Save.dungeonLayout.SlotsPerFloor <= 0)
            {
                return;
            }

            int slotsPerFloor = Save.dungeonLayout.SlotsPerFloor;
            int floorCount = Save.dungeonLayout.FloorCount;
            _selectedSlotIndex++;
            if (_selectedSlotIndex >= slotsPerFloor)
            {
                _selectedSlotIndex = 0;
                _selectedFloorIndex = (_selectedFloorIndex + 1) % Mathf.Max(1, floorCount);
            }
        }

        public bool TryPlaceSelectedStructure(string structureId, out string bannerKey)
        {
            return TryPlaceSelectedStructure(structureId, allowReplace: false, out bannerKey);
        }


        public void CycleSelectedMvpRoomSlotTarget()
        {
            if (Save == null) return;
            if (Save.validatedCanonicalSpatialState != null && Save.validatedCanonicalSpatialState.Floors.Length > 1)
            {
                RoomSpatialInstance[] rooms = SelectedCanonicalRooms;
                int selected = Array.FindIndex(rooms, value => value.RoomInstanceId == SelectedCanonicalRoomInstanceId);
                if (rooms.Length != 0) _selectedCanonicalRoomInstanceId = rooms[(selected + 1) % rooms.Length].RoomInstanceId;
                return;
            }
            MvpDungeonFloorSlotLayout layout = MvpRoomSlotLayoutResolver.ResolveDefaultFloor(
                Save, _runSimulationService?.Config, Content?.ProductionSpatialContent);
            int count = layout?.Rooms == null ? 0 : layout.Rooms.Length;
            if (count <= 0)
            {
                Save.mvpSelectedRoomSlotIndex = 0;
            }
            else
            {
                Save.mvpSelectedRoomSlotIndex = (MvpRoomSlotTargetResolver.ResolveClampedSelectedRoomIndex(Save, layout) + 1) % count;
            }
            SaveService?.Save(Save, SaveReason.ManualDev);
        }

        public bool TryAddSecondMvpBasicRoomSlot()
        {
            if (Save == null)
            {
                return false;
            }

            // Native R1->R2 construction is deferred to Phase 3. Never re-open the legacy writer.
            if (CanonicalMvpRouteProjection.IsCanonical(Save)) return false;
            bool added = MvpRoomSlotLayoutResolver.TryAddSecondBasicRoomSlot(Save, _runSimulationService?.Config);
            if (added)
            {
                SaveService?.Save(Save, SaveReason.ManualDev);
            }

            return added;
        }

        public bool TryMvpPlaceOrModifySelectedStructure(string structureId, out string bannerKey)
        {
            return TryPlaceSelectedStructure(structureId, allowReplace: true, out bannerKey);
        }

        public bool TryMvpPlaceOrModifySelectedPlacement(string categoryId, string optionId, out MvpDungeonPlacementEntry priorEntry, out MvpDungeonPlacementEntry newEntry, out string bannerKey)
        {
            return TryMvpPlaceOrModifySelectedPlacement(categoryId, optionId, out priorEntry, out newEntry, out bannerKey, out _, false);
        }

        public bool TryMvpPlaceOrModifySelectedPlacement(string categoryId, string optionId, out MvpDungeonPlacementEntry priorEntry, out MvpDungeonPlacementEntry newEntry, out string bannerKey, out string failureFeedback)
        {
            return TryMvpPlaceOrModifySelectedPlacement(categoryId, optionId, out priorEntry, out newEntry, out bannerKey, out failureFeedback, false);
        }

        public bool TryMvpPlaceOrModifySelectedPlacementEnforcingRoomTarget(string categoryId, string optionId, out MvpDungeonPlacementEntry priorEntry, out MvpDungeonPlacementEntry newEntry, out string bannerKey, out string failureFeedback)
        {
            return TryMvpPlaceOrModifySelectedPlacement(categoryId, optionId, out priorEntry, out newEntry, out bannerKey, out failureFeedback, out _, true);
        }

        public bool TryMvpPlaceOrModifySelectedPlacementEnforcingRoomTarget(string categoryId, string optionId, out MvpDungeonPlacementEntry priorEntry, out MvpDungeonPlacementEntry newEntry, out string bannerKey, out string failureFeedback, out string targetFeedback)
        {
            return TryMvpPlaceOrModifySelectedPlacement(categoryId, optionId, out priorEntry, out newEntry, out bannerKey, out failureFeedback, out targetFeedback, true);
        }

        private bool TryMvpPlaceOrModifySelectedPlacement(string categoryId, string optionId, out MvpDungeonPlacementEntry priorEntry, out MvpDungeonPlacementEntry newEntry, out string bannerKey, out string failureFeedback, bool enforceSelectedRoomTarget)
        {
            return TryMvpPlaceOrModifySelectedPlacement(categoryId, optionId, out priorEntry, out newEntry, out bannerKey, out failureFeedback, out _, enforceSelectedRoomTarget);
        }

        private bool TryMvpPlaceOrModifySelectedPlacement(string categoryId, string optionId, out MvpDungeonPlacementEntry priorEntry, out MvpDungeonPlacementEntry newEntry, out string bannerKey, out string failureFeedback, out string targetFeedback, bool enforceSelectedRoomTarget)
        {
            priorEntry = null;
            newEntry = null;
            failureFeedback = string.Empty;
            targetFeedback = string.Empty;
            bannerKey = "ui.banner.place_success";
            if (Save == null || !MvpDungeonPlacementIds.IsAllowedCategory(categoryId) || !MvpDungeonPlacementIds.IsAllowedOption(optionId))
            {
                bannerKey = "ui.banner.place_failed";
                return false;
            }

            if (!MvpDungeonPlacementIds.TryGetCategoryForOption(optionId, out string optionCategoryId) ||
                !string.Equals(optionCategoryId, categoryId, StringComparison.Ordinal))
            {
                bannerKey = "ui.banner.place_failed";
                return false;
            }

            if (Save.structureRuntime != null && Save.structureRuntime.PlacementLocked)
            {
                bannerKey = "ui.banner.place_blocked_heat_crisis";
                return false;
            }

            if (CanonicalMvpRouteProjection.HasCanonicalLookingState(Save))
            {
                if (!string.Equals(categoryId, MvpDungeonPlacementIds.RoomCategoryId, StringComparison.Ordinal))
                {
                    GateEvaluationResult purchaseGate = _restrictedActionGate.Evaluate(
                        new GateEvaluationInput(RestrictedActionType.Purchase, IsOnline, VerificationPending));
                    if (!purchaseGate.Allowed)
                    {
                        bannerKey = purchaseGate.MessageKey;
                        return false;
                    }
                }
                if (Save.validatedCanonicalSpatialState == null ||
                    (Save.validatedCanonicalSpatialState.Floors.Length != 0 && SelectedCanonicalFloor == null))
                {
                    bannerKey = Gd66MigrationReasonRegistry.PlayerLocalizationKey(
                        CanonicalMvpRouteProjection.ContradictoryAuthorityReason);
                    return false;
                }
                string targetRoomId = SelectedCanonicalRoomInstanceId;
                DetachedCanonicalWriteResult written = SaveService.ExecuteCanonicalMutation(Save,
                    DetachedCanonicalMutationRequest.Place(categoryId, optionId, targetRoomId,
                        SelectedCanonicalFloorInstanceId,
                        string.Equals(categoryId, MvpDungeonPlacementIds.RoomCategoryId,
                            StringComparison.Ordinal) ? (TileCoordinate?)null :
                            _selectedRoomLocalContentPosition));
                if (!written.IsSuccess)
                {
                    string playerKey = Gd66MigrationReasonRegistry.PlayerLocalizationKey(written.Reason);
                    if (written.IsNoOp)
                        bannerKey = "ui.banner.place_failed";
                    else if (string.Equals(written.Reason,
                        DetachedSpatialMigrationPreparer.CapacityReason, StringComparison.Ordinal))
                        bannerKey = "ui.banner.place_room_capacity_full";
                    else
                        bannerKey = written.Reason == DungeonBuilder.M0.Economy.ContentAcquisitionEconomySnapshot.InsufficientReason ||
                            written.Reason == DungeonBuilder.M0.Economy.ContentAcquisitionEconomySnapshot.InvalidReason
                            ? written.Reason : string.IsNullOrEmpty(playerKey) ? "ui.banner.place_failed" : playerKey;
                    return false;
                }
                // Canonical state remains the sole spatial authority. This detached entry exists
                // only so the existing localized action feedback can describe the mutation.
                newEntry = new MvpDungeonPlacementEntry(categoryId, optionId, 0);
                bannerKey = "ui.banner.place_success";
                return true;
            }

            if (enforceSelectedRoomTarget && !string.Equals(categoryId, MvpDungeonPlacementIds.RoomCategoryId, StringComparison.Ordinal))
            {
                MvpDungeonFloorSlotLayout targetLayout = MvpRoomSlotLayoutResolver.ResolveDefaultFloor(Save, _runSimulationService?.Config);
                int targetIndex = MvpRoomSlotTargetResolver.ResolveClampedSelectedRoomIndex(Save, targetLayout);
                MvpDungeonRoomInstance targetRoom = targetLayout?.Rooms != null && targetLayout.Rooms.Length > targetIndex ? targetLayout.Rooms[targetIndex] : null;
                if (!MvpRoomSlotTargetResolver.CanAccept(targetRoom, categoryId))
                {
                    bannerKey = "ui.banner.place_failed";
                    failureFeedback = MvpRoomSlotTargetPresenter.BuildNoValidSlotText(targetLayout, targetIndex, categoryId, (key, fallback) => Content != null ? Content.GetString(key, fallback) : fallback);
                    return false;
                }
            }

            if (Save.mvpDungeonPlacements == null)
            {
                Save.mvpDungeonPlacements = new MvpDungeonPlacementState();
            }

            if (Save.mvpDungeonPlacements.Entries == null)
            {
                Save.mvpDungeonPlacements.Entries = new List<MvpDungeonPlacementEntry>();
            }

            if (Save.mvpDungeonFloorLayout == null)
            {
                Save.mvpDungeonFloorLayout = MvpDungeonFloorLayoutState.CreateEmptyStarterFloor();
            }

            if (Save.mvpDungeonFloorLayout.Nodes == null)
            {
                Save.mvpDungeonFloorLayout.Nodes = MvpDungeonFloorLayoutState.CreateEmptyStarterFloor().Nodes;
            }

            if (Save.mvpDungeonFloorLayout.NextRevision < 1)
            {
                Save.mvpDungeonFloorLayout.NextRevision = 1;
            }

            MvpDungeonFloorSlotLayout feedbackTargetLayout = MvpRoomSlotLayoutResolver.ResolveDefaultFloor(Save, _runSimulationService?.Config);
            int selectedRoomSlotIndex = MvpRoomSlotTargetResolver.ResolveClampedSelectedRoomIndex(Save, feedbackTargetLayout);
            string priorRoomTargetOptionId = ResolveRoomTargetOptionId(feedbackTargetLayout, selectedRoomSlotIndex, categoryId);
            bool shouldPersistRoomSlotAssignment = enforceSelectedRoomTarget && !string.Equals(categoryId, MvpDungeonPlacementIds.RoomCategoryId, StringComparison.Ordinal);

            int existingIndex = Save.mvpDungeonPlacements.Entries.FindIndex(entry =>
                entry != null && string.Equals(entry.CategoryId, categoryId, StringComparison.Ordinal));
            if (existingIndex >= 0)
            {
                MvpDungeonPlacementEntry existing = Save.mvpDungeonPlacements.Entries[existingIndex];
                priorEntry = new MvpDungeonPlacementEntry(existing.CategoryId, existing.OptionId, existing.Revision);
                if (string.Equals(existing.OptionId, optionId, StringComparison.Ordinal) &&
                    (!shouldPersistRoomSlotAssignment || string.Equals(priorRoomTargetOptionId, optionId, StringComparison.Ordinal)))
                {
                    newEntry = new MvpDungeonPlacementEntry(existing.CategoryId, existing.OptionId, existing.Revision);
                    if (enforceSelectedRoomTarget)
                    {
                        targetFeedback = MvpStructurePlacementFeedbackPresenter.BuildRoomTargetedPlacementFeedbackText(
                            selectedRoomSlotIndex,
                            categoryId,
                            priorRoomTargetOptionId,
                            optionId,
                            (key, fallback) => Content != null ? Content.GetString(key, fallback) : fallback);
                    }

                    bannerKey = "ui.banner.place_success";
                    return true;
                }

                existing.OptionId = optionId;
                existing.Revision = Math.Max(1, Save.mvpDungeonPlacements.NextRevision);
                newEntry = existing;
            }
            else
            {
                newEntry = new MvpDungeonPlacementEntry(categoryId, optionId, Math.Max(1, Save.mvpDungeonPlacements.NextRevision));
                Save.mvpDungeonPlacements.Entries.Add(newEntry);
            }

            Save.mvpDungeonPlacements.NextRevision = Math.Max(newEntry.Revision + 1, Save.mvpDungeonPlacements.NextRevision + 1);
            UpsertMvpDungeonNodePlacement(Save.mvpDungeonFloorLayout, newEntry);
            if (string.Equals(categoryId, MvpDungeonPlacementIds.RoomCategoryId, StringComparison.Ordinal))
            {
                MvpDungeonFloorSlotLayout targetLayout = MvpRoomSlotLayoutResolver.ResolveDefaultFloor(Save, _runSimulationService?.Config);
                int roomIndex = MvpRoomSlotTargetResolver.ResolveClampedSelectedRoomIndex(Save, targetLayout);
                MvpRoomSlotLayoutResolver.SetPersistedRoomOptionIfPresent(Save, _runSimulationService?.Config, roomIndex, optionId);
            }

            if (shouldPersistRoomSlotAssignment &&
                !MvpRoomSlotLayoutResolver.TryAssignToPersistedRoom(Save, _runSimulationService?.Config, selectedRoomSlotIndex, categoryId, optionId))
            {
                bannerKey = "ui.banner.place_failed";
                return false;
            }

            if (enforceSelectedRoomTarget)
            {
                targetFeedback = MvpStructurePlacementFeedbackPresenter.BuildRoomTargetedPlacementFeedbackText(
                    selectedRoomSlotIndex,
                    categoryId,
                    priorRoomTargetOptionId,
                    optionId,
                    (key, fallback) => Content != null ? Content.GetString(key, fallback) : fallback);
            }

            SaveService?.Save(Save, SaveReason.ManualDev);
            return true;
        }

        private string _selectedActiveAssignmentId;

        private RoomContentAssignment[] ActiveContentForPlayer()
        {
            if (SelectedCanonicalFloor == null)
                return Array.Empty<RoomContentAssignment>();
            string roomId = SelectedCanonicalRoomInstanceId;
            // Canonical floors and assignments already have an ordinal, validated ordering.
            return SelectedCanonicalFloor.RoomContents.Assignments
                .Where(value => string.Equals(value.RoomInstanceId, roomId, StringComparison.Ordinal)).ToArray();
        }

        public string SelectedActiveAssignmentId
        {
            get
            {
                RoomContentAssignment[] active = ActiveContentForPlayer();
                if (!active.Any(value => value.AssignmentId == _selectedActiveAssignmentId))
                    _selectedActiveAssignmentId = active.FirstOrDefault()?.AssignmentId;
                return _selectedActiveAssignmentId;
            }
        }

        public void CycleActiveContent()
        {
            string selected = SelectedActiveAssignmentId;
            RoomContentAssignment[] active = ActiveContentForPlayer();
            if (active.Length == 0) return;
            int index = Array.FindIndex(active, value => value.AssignmentId == selected);
            _selectedActiveAssignmentId = active[(index + 1) % active.Length].AssignmentId;
        }

        public string ActiveContentSelectionText
        {
            get
            {
                string selected = SelectedActiveAssignmentId;
                RoomContentAssignment[] active = ActiveContentForPlayer();
                RoomContentAssignment item = active.FirstOrDefault(value => value.AssignmentId == selected);
                if (item == null) return LocalizeReturnedContent("ui.active_content.empty");
                string name = MvpDungeonPlacementPresenter.ResolveOptionName(item.OptionId,
                    (key, fallback) => LocalizeReturnedContent(key));
                return string.Format(CultureInfo.InvariantCulture, LocalizeReturnedContent("ui.active_content.selection"),
                    Array.IndexOf(active, item) + 1, active.Length, name);
            }
        }

        public bool TryUnassignSelectedActiveContent()
        {
            string reason;
            bool success = false;
            if (SaveService == null || SelectedCanonicalFloor == null)
                reason = DetachedCanonicalSpatialMutation.ValidationFailedReason;
            else if (Save.structureRuntime?.PlacementLocked == true)
                reason = "ui.banner.place_blocked_heat_crisis";
            else
            {
                DetachedCanonicalWriteResult result = SaveService.ExecuteCanonicalMutation(Save,
                    DetachedCanonicalMutationRequest.Unassign(SelectedActiveAssignmentId, SelectedCanonicalFloorInstanceId));
                success = result.IsSuccess;
                reason = success ? "ui.active_content.success" : result.Reason;
            }
            string playerKey = Gd66MigrationReasonRegistry.PlayerLocalizationKey(reason);
            SetBanner(LocalizeReturnedContent(string.IsNullOrEmpty(playerKey) ? reason : playerKey));
            return success;
        }

        private string _selectedReturnedAssignmentId;

        private ReturnedStructuralContent[] ReturnedContentForPlayer()
        {
            return Save?.validatedCanonicalSpatialState != null
                ? Save.validatedCanonicalSpatialState.LifecycleAndOwnership.ReturnedContents
                : Array.Empty<ReturnedStructuralContent>();
        }

        public string SelectedReturnedAssignmentId
        {
            get
            {
                ReturnedStructuralContent[] returned = ReturnedContentForPlayer();
                if (!returned.Any(value => value.AssignmentId == _selectedReturnedAssignmentId))
                    _selectedReturnedAssignmentId = returned.FirstOrDefault()?.AssignmentId;
                return _selectedReturnedAssignmentId;
            }
        }

        public void CycleReturnedContent()
        {
            string selected = SelectedReturnedAssignmentId;
            ReturnedStructuralContent[] returned = ReturnedContentForPlayer();
            if (returned.Length == 0) return;
            int index = Array.FindIndex(returned, value => value.AssignmentId == selected);
            _selectedReturnedAssignmentId = returned[(index + 1) % returned.Length].AssignmentId;
        }

        public string ReturnedContentSelectionText
        {
            get
            {
                string selected = SelectedReturnedAssignmentId;
                ReturnedStructuralContent[] returned = ReturnedContentForPlayer();
                ReturnedStructuralContent item = returned.FirstOrDefault(value => value.AssignmentId == selected);
                if (item == null) return LocalizeReturnedContent("ui.returned_content.empty");
                string name = MvpDungeonPlacementPresenter.ResolveOptionName(item.OptionId,
                    (key, fallback) => LocalizeReturnedContent(key));
                return string.Format(CultureInfo.InvariantCulture, LocalizeReturnedContent("ui.returned_content.selection"),
                    Array.IndexOf(returned, item) + 1, returned.Length, name);
            }
        }

        public bool TryRedeploySelectedReturnedContent()
        {
            string reason;
            bool success = false;
            if (SaveService == null || SelectedCanonicalFloor == null)
                reason = DetachedCanonicalSpatialMutation.ValidationFailedReason;
            else if (Save.structureRuntime?.PlacementLocked == true)
                reason = "ui.banner.place_blocked_heat_crisis";
            else
            {
                string target = SelectedCanonicalRoomInstanceId;
                DetachedCanonicalWriteResult result = SaveService.ExecuteCanonicalMutation(Save,
                    DetachedCanonicalMutationRequest.Redeploy(SelectedReturnedAssignmentId, target,
                        SelectedCanonicalFloorInstanceId, _selectedRoomLocalContentPosition));
                success = result.IsSuccess;
                reason = success ? "ui.returned_content.success" : result.Reason;
            }
            string playerKey = Gd66MigrationReasonRegistry.PlayerLocalizationKey(reason);
            SetBanner(LocalizeReturnedContent(string.IsNullOrEmpty(playerKey) ? reason : playerKey));
            return success;
        }

        private string LocalizeReturnedContent(string key) => Content != null ? Content.GetString(key, key) : key;

        internal static string ResolveCanonicalMutationTargetRoomId(SaveData save,
            RunSimulationConfig legacyConfig, ProductionSpatialContentSnapshot production,
            MvpOrderedRouteRoom[] rooms)
        {
            if (rooms == null || rooms.Length == 0) return null;
            MvpDungeonFloorSlotLayout layout = MvpRoomSlotLayoutResolver.ResolveDefaultFloor(
                save, legacyConfig, production);
            int selected = MvpRoomSlotTargetResolver.ResolveClampedSelectedRoomIndex(save, layout);
            return selected >= 0 && selected < rooms.Length ? rooms[selected].RoomInstanceId : null;
        }

        private static string ResolveRoomTargetOptionId(MvpDungeonFloorSlotLayout layout, int roomIndex, string categoryId)
        {
            if (layout?.Rooms == null || layout.Rooms.Length == 0)
            {
                return string.Empty;
            }

            int clampedIndex = Math.Min(Math.Max(0, roomIndex), layout.Rooms.Length - 1);
            MvpDungeonRoomInstance room = layout.Rooms[clampedIndex];
            if (room == null)
            {
                return string.Empty;
            }

            if (string.Equals(categoryId, MvpDungeonPlacementIds.RoomCategoryId, StringComparison.Ordinal))
            {
                return room.RoomOptionId ?? string.Empty;
            }

            string[] assigned = null;
            switch (categoryId)
            {
                case MvpDungeonPlacementIds.MonsterCategoryId:
                    assigned = room.AssignedMonsterOptionIds;
                    break;
                case MvpDungeonPlacementIds.TrapCategoryId:
                    assigned = room.AssignedTrapOptionIds;
                    break;
                case MvpDungeonPlacementIds.LootNodeCategoryId:
                    assigned = room.AssignedLootNodeOptionIds;
                    break;
            }

            return assigned != null && assigned.Length > 0 ? assigned[0] : string.Empty;
        }

        private static void UpsertMvpDungeonNodePlacement(MvpDungeonFloorLayoutState layout, MvpDungeonPlacementEntry placement)
        {
            if (layout == null || placement == null ||
                !MvpDungeonPlacementIds.IsAllowedCategory(placement.CategoryId) ||
                !MvpDungeonPlacementIds.IsAllowedOption(placement.OptionId))
            {
                return;
            }

            int nodeIndex = MvpDungeonLayoutResolver.ResolveNodeIndexForCategory(placement.CategoryId);
            MvpDungeonNodeState node = layout.Nodes.FirstOrDefault(existing => existing != null && existing.FloorIndex == 0 && existing.NodeIndex == nodeIndex);
            if (node == null)
            {
                node = new MvpDungeonNodeState
                {
                    FloorIndex = 0,
                    NodeIndex = nodeIndex,
                    SlotId = MvpDungeonLayoutResolver.ResolveSlotId(0, nodeIndex)
                };
                layout.Nodes.Add(node);
            }

            node.CategoryId = placement.CategoryId;
            node.OptionId = placement.OptionId;
            node.Revision = placement.Revision;
            if (string.IsNullOrWhiteSpace(node.SlotId))
            {
                node.SlotId = MvpDungeonLayoutResolver.ResolveSlotId(node.FloorIndex, node.NodeIndex);
            }

            layout.NextRevision = Math.Max(placement.Revision + 1, layout.NextRevision + 1);
        }

        private bool TryPlaceSelectedStructure(string structureId, bool allowReplace, out string bannerKey)
        {
            bannerKey = "ui.banner.place_success";
            if (Save?.dungeonLayout == null)
            {
                bannerKey = "ui.banner.place_failed";
                return false;
            }
            if (Save.structureRuntime != null && Save.structureRuntime.PlacementLocked)
            {
                bannerKey = "ui.banner.place_blocked_heat_crisis";
                return false;
            }

            try
            {
                _placementService.PlaceStructure(Save.dungeonLayout, _selectedFloorIndex, _selectedSlotIndex, structureId, allowReplace);
                SaveService?.Save(Save, SaveReason.ManualDev);
                RefreshStructureRuntimeLines();
                return true;
            }
            catch
            {
                bannerKey = "ui.banner.place_failed";
                return false;
            }
        }

        public bool SimulateStructureTick()
        {
            if (_structureSimulationPass == null || Save?.dungeonLayout == null || Save.structureRuntime == null)
            {
                return false;
            }

            long tick = Save.totalTicks + 1;
            StructureManaAuthorityMode manaMode = CanonicalMvpRouteProjection.IsCanonical(Save)
                ? StructureManaAuthorityMode.CanonicalPassive
                : StructureManaAuthorityMode.LegacyPrototype;
            _structureSimulationPass.SimulateTick(Save.dungeonLayout, Save.structureRuntime,
                tick, manaMode);
            Save.totalTicks = tick;
            CurrentHeat = Save.structureRuntime.Heat;
            RefreshStructureRuntimeLines();
            SaveService.Save(Save, SaveReason.ManualDev);
            return true;
        }

        public bool ResetCleanMvpValidationSession()
        {
            if (!DevPanelEnabled || Save == null)
            {
                return false;
            }

            if (CanonicalMvpRouteProjection.HasCanonicalLookingState(Save))
            {
                return false;
            }

            ApplyCleanMvpValidationBaseline(Save);
            _selectedFloorIndex = 0;
            _selectedSlotIndex = 0;
            _selectedRunHistoryIndex = -1;
            _activeSessionTickCount = 0;

            if (_structureSimulationPass != null && Save.structureRuntime != null)
            {
                _structureSimulationPass.NormalizeRuntimeFlags(Save.structureRuntime);
            }

            CurrentHeat = Save.structureRuntime != null ? Save.structureRuntime.Heat : 0d;
            if (Save.timeProvenance?.Mode != TimeProvenance.PreciseMode)
                Save.lastSavedUtcUnix = TimeUtil.UtcNowUnixSeconds();
            CaptureOfflineSummaryDiagnostics();
            RefreshDashboardState();
            RefreshOfflineSummaryLines();
            RefreshStructureRuntimeLines();
            RefreshRunLine();
            SaveService?.Save(Save, SaveReason.ManualDev);
            SaveLine = "Save: ManualDev";
            return true;
        }

        internal static void ApplyCleanMvpValidationBaseline(SaveData save)
        {
            if (save == null || CanonicalMvpRouteProjection.HasCanonicalLookingState(save))
            {
                return;
            }

            save.totalTicks = 0;
            save.lastPausedUtcUnix = 0;
            save.lastResumedUtcUnix = 0;
            save.dungeonLayout = DungeonLayoutState.CreateEmpty(SaveMigration.DefaultFloorCount, SaveMigration.DefaultSlotsPerFloor);
            save.mvpDungeonPlacements = new MvpDungeonPlacementState();
            save.mvpDungeonFloorLayout = MvpDungeonFloorLayoutState.CreateEmptyStarterFloor();
            save.mvpRoomSlotAssignments = new MvpRoomSlotAssignmentCollection();
            save.structureRuntime = new StructureRuntimeState();
            save.runHistory = new RunHistoryState();
            save.completedObjectives = new CompletedObjectiveState();
            save.researchPending = null;
            save.researchProgress = null;
            save.completedResearch = new CompletedResearchState();
            save.lastOfflineSummary = null;
        }

        public bool SimulateMvpActiveLoopOnce(out bool didApplyStructureTick)
        {
            return SimulateMvpActiveLoopOnce(out didApplyStructureTick, RunPostureResolver.BalancedId);
        }

        public bool SimulateMvpActiveLoopOnce(out bool didApplyStructureTick, string postureId)
        {
            didApplyStructureTick = false;
            if (_runSimulationService == null || Save?.structureRuntime == null || Save.runHistory == null)
            {
                return false;
            }

            if (!TryResolveRunnableMvpRoute(out MvpOrderedRouteRoom[] route, out string rejectionReasonKey))
            {
                ApplyRunRejection(rejectionReasonKey);
                return false;
            }

            if (!CanonicalMvpRouteProjection.IsCanonical(Save) &&
                _structureSimulationPass != null && Save.dungeonLayout != null)
            {
                didApplyStructureTick = SimulateStructureTick();
            }

            return SimulateResolvedRoute(postureId, route);
        }

        public bool SimulateRunOnce()
        {
            return SimulateRunOnce(RunPostureResolver.BalancedId);
        }

        public bool SimulateRunOnce(string postureId)
        {
            if (!FlushForeground()) { ApplyRunRejection("ui.living.blocked"); return false; }
            if (!TryResolveRunnableMvpRoute(out MvpOrderedRouteRoom[] route, out string rejectionReasonKey))
            {
                ApplyRunRejection(rejectionReasonKey);
                return false;
            }
            return SimulateResolvedRoute(postureId, route);
        }

        private bool TryResolveRunnableMvpRoute(out MvpOrderedRouteRoom[] route, out string rejectionReasonKey)
        {
            LastRunRejectionReasonKey = string.Empty;
            route = Array.Empty<MvpOrderedRouteRoom>();
            rejectionReasonKey = string.Empty;
            if (_runSimulationService == null || Save?.structureRuntime == null || Save.runHistory == null) return false;
            CanonicalMvpRouteProjectionResult authority =
                CanonicalMvpRouteProjection.InspectWithProductionContent(
                    Save, Content?.ProductionSpatialContent);
            if (authority.AuthorityState ==
                CanonicalMvpRuntimeAuthorityState.ContradictoryCanonical)
            {
                rejectionReasonKey = Gd66MigrationReasonRegistry.PlayerLocalizationKey(
                    authority.Reason);
                return false;
            }
            route = authority.AuthorityState == CanonicalMvpRuntimeAuthorityState.ValidatedCanonical
                ? authority.Rooms
                : MvpOrderedRoomRouteResolver.Resolve(Save, _runSimulationService.Config);
            bool hasMultipleActiveFloors = SaveSpatialMigrationLimits != null &&
                CanonicalActiveFloorResolver.TryResolve(Save, SaveSpatialMigrationLimits.Canonical.Spatial, out int activeFloorCount) &&
                activeFloorCount > 1;
            if (authority.AuthorityState == CanonicalMvpRuntimeAuthorityState.ValidatedCanonical &&
                route.Length == 0 && !hasMultipleActiveFloors)
            {
                rejectionReasonKey = RunSimulationService.RouteNoEncounterKey;
                return false;
            }
            bool hasOptionalBranch = authority.AuthorityState == CanonicalMvpRuntimeAuthorityState.ValidatedCanonical &&
                Save.validatedCanonicalSpatialState.Floors.Any(f => f.ActivationState == FloorActivationState.Active &&
                    f.Layout.Edges.Any(e => e.Classification == RouteClassification.Optional));
            if (!hasMultipleActiveFloors && route.Length > 1 && !Array.Exists(route, room => room != null && room.HasActiveContent) && !hasOptionalBranch)
            {
                rejectionReasonKey = RunSimulationService.RouteNoEncounterKey;
                return false;
            }
            return true;
        }

        private void ApplyRunRejection(string rejectionReasonKey)
        {
            LastRunRejectionReasonKey = rejectionReasonKey ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(LastRunRejectionReasonKey))
                SetBanner(Content != null ? Content.GetString(LastRunRejectionReasonKey, LastRunRejectionReasonKey) : LastRunRejectionReasonKey);
        }

        private bool SimulateResolvedRoute(string postureId, MvpOrderedRouteRoom[] route)
        {
            if (CanonicalMvpRouteProjection.IsCanonical(Save))
            {
                var result = SaveService?.CommitPhaseFiveBRun(Save, _runSimulationService, postureId);
                if (result?.IsSuccess != true)
                {
                    ApplyRunRejection(result?.Reason != null && result.Reason.StartsWith("branch.", StringComparison.Ordinal)
                        ? result.Reason : "branch.run.commit_failed");
                    return false;
                }
                SelectLatestRunOutcome(); RefreshRunLine();
                return true;
            }
            SaveService?.InvalidateRenovationUndo();
            long tickStarted = Save.totalTicks;
            int sequence = Math.Max(1, Save.runHistory.NextRunSequence);
            RunOutcomeRecord outcome = _runSimulationService.SimulateRoute(Save.structureRuntime, tickStarted, sequence, postureId, route);
            RunSimulationConfig config = _runSimulationService.Config;
            CurrentHeat = Save.structureRuntime.Heat;
            RefreshStructureRuntimeLines();
            int deterministicSeed = outcome.LootExtractionSummary != null
                ? outcome.LootExtractionSummary.DeterministicSeed
                : sequence;
            RunLootHeatCoolingSummary coolingSummary = LootHeatCoolingResolver.Resolve(config, outcome.LootExtractionSummary, CurrentHeat, deterministicSeed);
            outcome.LootHeatCoolingSummary = coolingSummary;
            if (coolingSummary.RuleResolved && coolingSummary.AppliedHeatDelta != 0d)
            {
                ApplyHeatDelta(coolingSummary.AppliedHeatDelta);
                coolingSummary.HeatAfterCooling = CurrentHeat;
                coolingSummary.AppliedHeatDelta = CurrentHeat - coolingSummary.HeatBeforeCooling;
            }

            Save.runHistory.AppendOutcome(outcome, config.MaxRunHistoryEntries);
            Save.runHistory.NextRunSequence = sequence + 1;
            MvpFirstSessionObjectiveCompletionApplier.ApplyIfComplete(
                Save, config, Content?.ProductionSpatialContent);
            SelectLatestRunOutcome();
            RefreshRunLine();
            SaveService.Save(Save, SaveReason.ManualDev);
            return true;
        }

        public bool SelectPreviousRunOutcome()
        {
            if (!TryGetRunHistoryCount(out int historyCount))
            {
                return false;
            }

            int previous = Math.Max(0, _selectedRunHistoryIndex - 1);
            if (previous == _selectedRunHistoryIndex)
            {
                return false;
            }

            _selectedRunHistoryIndex = previous;
            return true;
        }

        public bool SelectNextRunOutcome()
        {
            if (!TryGetRunHistoryCount(out int historyCount))
            {
                return false;
            }

            int next = Math.Min(historyCount - 1, _selectedRunHistoryIndex + 1);
            if (next == _selectedRunHistoryIndex)
            {
                return false;
            }

            _selectedRunHistoryIndex = next;
            return true;
        }

        public bool SelectLatestRunOutcome()
        {
            if (!TryGetRunHistoryCount(out int historyCount))
            {
                return false;
            }

            int latestIndex = historyCount - 1;
            if (_selectedRunHistoryIndex == latestIndex)
            {
                return false;
            }

            _selectedRunHistoryIndex = latestIndex;
            return true;
        }

        public string GetSelectedSlotStructureId()
        {
            if (Save?.dungeonLayout?.Slots == null)
            {
                return string.Empty;
            }

            for (int i = 0; i < Save.dungeonLayout.Slots.Count; i++)
            {
                DungeonSlot slot = Save.dungeonLayout.Slots[i];
                if (slot.FloorIndex == _selectedFloorIndex && slot.SlotIndex == _selectedSlotIndex)
                {
                    return slot.StructureId ?? string.Empty;
                }
            }

            return string.Empty;
        }

        public void CaptureOfflineSummaryDiagnostics()
        {
            if (Save == null)
            {
                return;
            }

            Save.lastOfflineSummary = ResolveOfflineSummary();
        }

#if UNITY_EDITOR
        internal bool SetResearchPendingScaffold()
        {
            if (Save == null)
            {
                return false;
            }

            ResearchPendingValidationResult result = ResearchPendingResolver.ResolveScaffold(GetResearchPendingScaffoldConfig());
            if (CanonicalMvpRouteProjection.HasCanonicalLookingState(Save) &&
                (ResearchTimingRules.IsPaidReference(Save.researchProgress?.RuleSourceIdUsed) ||
                 CompletedResearchStateResolver.HasCompletedProject(Save.completedResearch, result.ProjectId)))
                return false;
            if (!result.RuleResolved)
            {
                RefreshOfflineSummaryLines();
                return false;
            }

            Save.researchPending = new ResearchPendingState
            {
                SlotId = result.SlotId,
                ProjectId = result.ProjectId
            };
            ResearchProgressScaffoldConfig progressConfig = GetResearchProgressScaffoldConfig();
            Save.researchProgress = new ResearchProgressState
            {
                SlotId = result.SlotId,
                ProjectId = result.ProjectId,
                RuleSourceIdUsed = progressConfig != null ? progressConfig.ruleSourceId : string.Empty
            };
            SaveService?.Save(Save, SaveReason.ManualDev);
            RefreshOfflineSummaryLines();
            return true;
        }

        internal bool ClearResearchPendingScaffold()
        {
            if (Save == null || ResearchTimingRules.IsPaidReference(Save.researchProgress?.RuleSourceIdUsed))
            {
                return false;
            }

            Save.researchPending = null;
            Save.researchProgress = null;
            SaveService?.Save(Save, SaveReason.ManualDev);
            RefreshOfflineSummaryLines();
            return true;
        }

        internal bool ClaimResearchCompletionScaffold()
        {
            if (Save == null || ResearchTimingRules.IsPaidReference(Save.researchProgress?.RuleSourceIdUsed))
            {
                return false;
            }

            ResearchCompletionClaimApplySummary summary = ResearchCompletionClaimApplyResolver.Resolve(
                Save.researchPending,
                Save.researchProgress,
                Save.completedResearch,
                GetResearchCompletionEligibilityScaffoldConfig(),
                GetResearchCompletionClaimScaffoldConfig());
            if (!summary.WouldRecordCompletedResearch)
            {
                RefreshOfflineSummaryLines();
                return false;
            }

            CompletedResearchState completed = Save.completedResearch ?? new CompletedResearchState();
            string[] source = completed.ProjectIds ?? Array.Empty<string>();
            bool alreadyPresent = false;
            for (int i = 0; i < source.Length; i++)
            {
                if (string.Equals(source[i], summary.ProjectId, StringComparison.Ordinal))
                {
                    alreadyPresent = true;
                    break;
                }
            }

            if (!alreadyPresent)
            {
                var appended = new string[source.Length + 1];
                Array.Copy(source, appended, source.Length);
                appended[source.Length] = summary.ProjectId;
                completed.ProjectIds = appended;
            }
            else if (completed.ProjectIds == null)
            {
                completed.ProjectIds = source;
            }

            completed.LastCompletedProjectId = summary.ProjectId;
            completed.LastCompletionRuleSourceId = summary.RuleSourceIdUsed;
            Save.completedResearch = completed;
            MvpFirstSessionObjectiveCompletionApplier.ApplyIfComplete(
                Save, RunSimulationConfig, Content?.ProductionSpatialContent);
            Save.researchPending = null;
            Save.researchProgress = null;
            SaveService?.Save(Save, SaveReason.ManualDev);
            RefreshOfflineSummaryLines();
            return true;
        }

#endif

        public void RefreshOfflineSummaryLines()
        {
            OfflineSummary summary = Save != null && IsUsablePersistedOfflineSummary(Save.lastOfflineSummary)
                ? Save.lastOfflineSummary
                : ResolveOfflineSummary();
            ResearchPendingValidationResult research = ResearchPendingResolver.Resolve(
                Save != null ? Save.researchPending : null,
                GetResearchPendingScaffoldConfig());

            const string offlineFormatKey = "ui.dev.offline_summary_format";
            string offlineFormat = Content != null ? Content.GetString(offlineFormatKey, offlineFormatKey) : offlineFormatKey;
            OfflineSummaryLine = string.Equals(offlineFormat, offlineFormatKey, StringComparison.Ordinal)
                ? offlineFormatKey
                : string.Format(
                    offlineFormat,
                    summary.RuleResolved,
                    summary.DeterministicErrorCode,
                    summary.OfflineSecondsObserved,
                    summary.OfflineWindowClamped,
                    summary.WouldProcessOfflineProgress,
                    summary.RuleSourceIdUsed ?? string.Empty);

            const string researchFormatKey = "ui.dev.research_pending_format";
            string researchFormat = Content != null ? Content.GetString(researchFormatKey, researchFormatKey) : researchFormatKey;
            ResearchPendingLine = string.Equals(researchFormat, researchFormatKey, StringComparison.Ordinal)
                ? researchFormatKey
                : string.Format(
                    researchFormat,
                    research.Pending,
                    research.SlotId ?? string.Empty,
                    research.ProjectId ?? string.Empty);

            const string validationFormatKey = "ui.dev.research_pending_validation_format";
            string validationFormat = Content != null ? Content.GetString(validationFormatKey, validationFormatKey) : validationFormatKey;
            ResearchPendingValidationLine = string.Equals(validationFormat, validationFormatKey, StringComparison.Ordinal)
                ? validationFormatKey
                : string.Format(
                    validationFormat,
                    research.RuleResolved,
                    research.DeterministicErrorCode,
                    research.RuleSourceIdUsed ?? string.Empty);

            ResearchPendingState progressPendingState = research.Pending && Save != null
                ? Save.researchPending
                : null;
            ResearchProgressSummary progress = ResearchProgressResolver.Resolve(
                progressPendingState,
                GetResearchProgressScaffoldConfig(),
                GetActiveSessionElapsedSeconds());
            const string progressFormatKey = "ui.dev.research_progress_format";
            string progressFormat = Content != null ? Content.GetString(progressFormatKey, progressFormatKey) : progressFormatKey;
            ResearchProgressLine = string.Equals(progressFormat, progressFormatKey, StringComparison.Ordinal)
                ? progressFormatKey
                : string.Format(
                    progressFormat,
                    progress.RuleResolved,
                    progress.DeterministicErrorCode,
                    progress.Pending,
                    progress.SlotId ?? string.Empty,
                    progress.ProjectId ?? string.Empty,
                    progress.ElapsedSecondsUsed,
                    progress.ProgressDeltaPreview,
                    progress.WouldCompleteResearch,
                    progress.RuleSourceIdUsed ?? string.Empty);

            ResearchProgressStateSummary progressState = ResearchProgressStateResolver.Resolve(
                progressPendingState,
                Save != null ? Save.researchProgress : null);
            const string progressStateFormatKey = "ui.dev.research_progress_state_format";
            string progressStateFormat = Content != null ? Content.GetString(progressStateFormatKey, progressStateFormatKey) : progressStateFormatKey;
            ResearchProgressStateLine = string.Equals(progressStateFormat, progressStateFormatKey, StringComparison.Ordinal)
                ? progressStateFormatKey
                : string.Format(
                    progressStateFormat,
                    progressState.RuleResolved,
                    progressState.DeterministicErrorCode,
                    progressState.Pending,
                    progressState.HasProgressState,
                    progressState.SlotId ?? string.Empty,
                    progressState.ProjectId ?? string.Empty,
                    progressState.ProgressUnits,
                    progressState.CompletionPending,
                    progressState.StateMatchesPending,
                    progressState.RuleSourceIdUsed ?? string.Empty);

            ResearchCompletionEligibilitySummary completionEligibility = ResearchCompletionEligibilityResolver.Resolve(
                progressPendingState,
                Save != null ? Save.researchProgress : null,
                GetResearchCompletionEligibilityScaffoldConfig());
            const string completionEligibilityFormatKey = "ui.dev.research_completion_eligibility_format";
            string completionEligibilityFormat = Content != null ? Content.GetString(completionEligibilityFormatKey, completionEligibilityFormatKey) : completionEligibilityFormatKey;
            ResearchCompletionEligibilityLine = string.Equals(completionEligibilityFormat, completionEligibilityFormatKey, StringComparison.Ordinal)
                ? completionEligibilityFormatKey
                : string.Format(
                    completionEligibilityFormat,
                    completionEligibility.RuleResolved,
                    completionEligibility.DeterministicErrorCode,
                    completionEligibility.Pending,
                    completionEligibility.HasProgressState,
                    completionEligibility.SlotId ?? string.Empty,
                    completionEligibility.ProjectId ?? string.Empty,
                    completionEligibility.ProgressUnits,
                    completionEligibility.RequiredProgressUnits,
                    completionEligibility.RemainingProgressUnits,
                    completionEligibility.EligibleForCompletion,
                    completionEligibility.WouldSetCompletionPending,
                    completionEligibility.WouldCompleteResearch,
                    completionEligibility.RuleSourceIdUsed ?? string.Empty);

            ResearchCompletionPendingApplySummary completionPendingApply = ResearchCompletionPendingApplyResolver.Resolve(
                progressPendingState,
                Save != null ? Save.researchProgress : null,
                GetResearchCompletionEligibilityScaffoldConfig());
            const string completionPendingApplyFormatKey = "ui.dev.research_completion_pending_apply_format";
            string completionPendingApplyFormat = Content != null ? Content.GetString(completionPendingApplyFormatKey, completionPendingApplyFormatKey) : completionPendingApplyFormatKey;
            ResearchCompletionPendingApplyLine = string.Equals(completionPendingApplyFormat, completionPendingApplyFormatKey, StringComparison.Ordinal)
                ? completionPendingApplyFormatKey
                : string.Format(
                    completionPendingApplyFormat,
                    completionPendingApply.RuleResolved,
                    completionPendingApply.DeterministicErrorCode,
                    completionPendingApply.Pending,
                    completionPendingApply.HasProgressState,
                    completionPendingApply.SlotId ?? string.Empty,
                    completionPendingApply.ProjectId ?? string.Empty,
                    completionPendingApply.ProgressUnits,
                    completionPendingApply.RequiredProgressUnits,
                    completionPendingApply.EligibleForCompletion,
                    completionPendingApply.AlreadyCompletionPending,
                    completionPendingApply.WouldSetCompletionPending,
                    completionPendingApply.WouldCompleteResearch,
                    completionPendingApply.RuleSourceIdUsed ?? string.Empty);

            ResearchCompletionClaimReadinessSummary claimReadiness = ResearchCompletionClaimReadinessResolver.Resolve(
                progressPendingState,
                Save != null ? Save.researchProgress : null,
                GetResearchCompletionEligibilityScaffoldConfig());
            const string claimReadinessFormatKey = "ui.dev.research_completion_claim_readiness_format";
            string claimReadinessFormat = Content != null ? Content.GetString(claimReadinessFormatKey, claimReadinessFormatKey) : claimReadinessFormatKey;
            ResearchCompletionClaimReadinessLine = string.Equals(claimReadinessFormat, claimReadinessFormatKey, StringComparison.Ordinal)
                ? claimReadinessFormatKey
                : string.Format(
                    claimReadinessFormat,
                    claimReadiness.RuleResolved,
                    claimReadiness.DeterministicErrorCode,
                    claimReadiness.Pending,
                    claimReadiness.HasProgressState,
                    claimReadiness.SlotId ?? string.Empty,
                    claimReadiness.ProjectId ?? string.Empty,
                    claimReadiness.ProgressUnits,
                    claimReadiness.RequiredProgressUnits,
                    claimReadiness.CompletionPending,
                    claimReadiness.EligibleForCompletion,
                    claimReadiness.ReadyForClaim,
                    claimReadiness.WouldCompleteResearch,
                    claimReadiness.WouldGrantRewards,
                    claimReadiness.WouldUnlockContent,
                    claimReadiness.WouldClearPending,
                    claimReadiness.RuleSourceIdUsed ?? string.Empty);

            ResearchStatusPresentation statusPresentation = ResearchStatusPresenter.Present(
                progressPendingState,
                Save != null ? Save.researchProgress : null,
                Save != null ? Save.completedResearch : null,
                GetResearchCompletionEligibilityScaffoldConfig());
            const string statusPresentationFormatKey = "ui.dev.research_status_presentation_format";
            string statusPresentationFormat = Content != null ? Content.GetString(statusPresentationFormatKey, statusPresentationFormatKey) : statusPresentationFormatKey;
            ResearchStatusPresentationLine = string.Equals(statusPresentationFormat, statusPresentationFormatKey, StringComparison.Ordinal)
                ? statusPresentationFormatKey
                : string.Format(
                    statusPresentationFormat,
                    statusPresentation.State,
                    statusPresentation.Pending,
                    statusPresentation.HasProgressState,
                    statusPresentation.HasCompletedState,
                    statusPresentation.SlotId ?? string.Empty,
                    statusPresentation.ProjectId ?? string.Empty,
                    statusPresentation.ProgressUnits,
                    statusPresentation.RequiredProgressUnits,
                    statusPresentation.CompletionPending,
                    statusPresentation.EligibleForCompletion,
                    statusPresentation.VerificationRequired,
                    statusPresentation.ReadyToClaim,
                    statusPresentation.Completed,
                    statusPresentation.BlockedOrInvalid,
                    statusPresentation.StatusLocalizationKey ?? string.Empty,
                    statusPresentation.RuleSourceIdUsed ?? string.Empty);

            PlayerResearchAuthoritySummary playerAuthority = CreatePlayerResearchActionHandler().ResolveAuthority();
            const string playerAuthorityFormatKey = "ui.dev.player_research_authority_format";
            string playerAuthorityFormat = Content != null ? Content.GetString(playerAuthorityFormatKey, playerAuthorityFormatKey) : playerAuthorityFormatKey;
            PlayerResearchAuthorityLine = string.Equals(playerAuthorityFormat, playerAuthorityFormatKey, StringComparison.Ordinal)
                ? playerAuthorityFormatKey
                : string.Format(playerAuthorityFormat, playerAuthority.State, playerAuthority.CanStart, playerAuthority.CanClaimLocalMvp,
                    playerAuthority.CanClaimProduction, playerAuthority.UsesLocalMvpAuthority, playerAuthority.ProductionVerificationAvailable,
                    playerAuthority.WouldCallServer, playerAuthority.FeedbackLocalizationKey ?? string.Empty);

            const string statusSafetyFormatKey = "ui.dev.research_status_safety_format";
            string statusSafetyFormat = Content != null ? Content.GetString(statusSafetyFormatKey, statusSafetyFormatKey) : statusSafetyFormatKey;
            ResearchStatusSafetyLine = string.Equals(statusSafetyFormat, statusSafetyFormatKey, StringComparison.Ordinal)
                ? statusSafetyFormatKey
                : string.Format(
                    statusSafetyFormat,
                    statusPresentation.CanClaimProduction,
                    statusPresentation.WouldGrantRewards,
                    statusPresentation.WouldUnlockContent,
                    statusPresentation.WouldChargeCosts,
                    statusPresentation.WouldProcessOfflineProgress);


            ResearchVerificationBoundarySummary verificationBoundary = ResearchVerificationBoundaryResolver.Resolve(
                progressPendingState,
                Save != null ? Save.researchProgress : null,
                Save != null ? Save.completedResearch : null,
                GetResearchCompletionEligibilityScaffoldConfig(),
                GetResearchVerificationScaffoldConfig());
            const string verificationBoundaryFormatKey = "ui.dev.research_verification_boundary_format";
            string verificationBoundaryFormat = Content != null ? Content.GetString(verificationBoundaryFormatKey, verificationBoundaryFormatKey) : verificationBoundaryFormatKey;
            ResearchVerificationBoundaryLine = string.Equals(verificationBoundaryFormat, verificationBoundaryFormatKey, StringComparison.Ordinal)
                ? verificationBoundaryFormatKey
                : string.Format(
                    verificationBoundaryFormat,
                    verificationBoundary.RuleResolved,
                    verificationBoundary.DeterministicErrorCode,
                    verificationBoundary.Pending,
                    verificationBoundary.HasProgressState,
                    verificationBoundary.HasCompletedState,
                    verificationBoundary.SlotId ?? string.Empty,
                    verificationBoundary.ProjectId ?? string.Empty,
                    verificationBoundary.ProgressUnits,
                    verificationBoundary.RequiredProgressUnits,
                    verificationBoundary.CompletionPending,
                    verificationBoundary.EligibleForCompletion,
                    verificationBoundary.AlreadyCompleted,
                    verificationBoundary.VerificationRequired,
                    verificationBoundary.VerificationAvailable,
                    verificationBoundary.VerificationSatisfied,
                    verificationBoundary.CanClaimProduction,
                    verificationBoundary.VerificationModeUsed ?? string.Empty,
                    verificationBoundary.RuleSourceIdUsed ?? string.Empty);

            const string verificationSafetyFormatKey = "ui.dev.research_verification_safety_format";
            string verificationSafetyFormat = Content != null ? Content.GetString(verificationSafetyFormatKey, verificationSafetyFormatKey) : verificationSafetyFormatKey;
            ResearchVerificationSafetyLine = string.Equals(verificationSafetyFormat, verificationSafetyFormatKey, StringComparison.Ordinal)
                ? verificationSafetyFormatKey
                : string.Format(
                    verificationSafetyFormat,
                    verificationBoundary.WouldCallServer,
                    verificationBoundary.WouldGrantRewards,
                    verificationBoundary.WouldUnlockContent,
                    verificationBoundary.WouldChargeCosts,
                    verificationBoundary.WouldProcessOfflineProgress);

            ResearchCompletionClaimApplySummary claimApply = ResearchCompletionClaimApplyResolver.Resolve(
                progressPendingState,
                Save != null ? Save.researchProgress : null,
                Save != null ? Save.completedResearch : null,
                GetResearchCompletionEligibilityScaffoldConfig(),
                GetResearchCompletionClaimScaffoldConfig());
            const string claimApplyFormatKey = "ui.dev.research_completion_claim_apply_format";
            string claimApplyFormat = Content != null ? Content.GetString(claimApplyFormatKey, claimApplyFormatKey) : claimApplyFormatKey;
            ResearchCompletionClaimApplyLine = string.Equals(claimApplyFormat, claimApplyFormatKey, StringComparison.Ordinal)
                ? claimApplyFormatKey
                : string.Format(
                    claimApplyFormat,
                    claimApply.RuleResolved,
                    claimApply.DeterministicErrorCode,
                    claimApply.Pending,
                    claimApply.HasProgressState,
                    claimApply.HasCompletedState,
                    claimApply.SlotId ?? string.Empty,
                    claimApply.ProjectId ?? string.Empty,
                    claimApply.ProgressUnits,
                    claimApply.RequiredProgressUnits,
                    claimApply.CompletionPending,
                    claimApply.EligibleForCompletion,
                    claimApply.ReadyForClaim,
                    claimApply.AlreadyCompleted,
                    claimApply.WouldRecordCompletedResearch,
                    claimApply.WouldClearPending,
                    claimApply.WouldClearProgress,
                    claimApply.WouldGrantRewards,
                    claimApply.WouldUnlockContent,
                    claimApply.WouldChargeCosts,
                    claimApply.WouldProcessOfflineProgress,
                    claimApply.RuleSourceIdUsed ?? string.Empty);

            CompletedResearchStateSummary completedResearch = CompletedResearchStateResolver.Resolve(
                Save != null ? Save.completedResearch : null,
                progressPendingState,
                Save != null ? Save.researchProgress : null);
            const string completedResearchFormatKey = "ui.dev.completed_research_state_format";
            string completedResearchFormat = Content != null ? Content.GetString(completedResearchFormatKey, completedResearchFormatKey) : completedResearchFormatKey;
            CompletedResearchStateLine = string.Equals(completedResearchFormat, completedResearchFormatKey, StringComparison.Ordinal)
                ? completedResearchFormatKey
                : string.Format(
                    completedResearchFormat,
                    completedResearch.RuleResolved,
                    completedResearch.DeterministicErrorCode,
                    completedResearch.HasCompletedState,
                    completedResearch.CompletedCount,
                    completedResearch.LastCompletedProjectId ?? string.Empty,
                    completedResearch.CurrentPendingProjectId ?? string.Empty,
                    completedResearch.CurrentProgressProjectId ?? string.Empty,
                    completedResearch.CurrentProjectAlreadyCompleted,
                    completedResearch.WouldBlockClaimAsDuplicate,
                    completedResearch.WouldGrantRewards,
                    completedResearch.WouldUnlockContent,
                    completedResearch.RuleSourceIdUsed ?? string.Empty);
        }

        private ResearchPendingScaffoldConfig GetResearchPendingScaffoldConfig()
        {
            return Content != null && Content.Bootstrap != null ? Content.Bootstrap.researchPendingScaffold : null;
        }

        private ResearchProgressScaffoldConfig GetResearchProgressScaffoldConfig()
        {
            return Content != null && Content.Bootstrap != null ? Content.Bootstrap.researchProgressScaffold : null;
        }

        private ResearchCompletionEligibilityScaffoldConfig GetResearchCompletionEligibilityScaffoldConfig()
        {
            return Content != null && Content.Bootstrap != null ? Content.Bootstrap.researchCompletionEligibilityScaffold : null;
        }

        private ResearchCompletionClaimScaffoldConfig GetResearchCompletionClaimScaffoldConfig()
        {
            return Content != null && Content.Bootstrap != null ? Content.Bootstrap.researchCompletionClaimScaffold : null;
        }

        private ResearchVerificationScaffoldConfig GetResearchVerificationScaffoldConfig()
        {
            return Content != null && Content.Bootstrap != null ? Content.Bootstrap.researchVerificationScaffold : null;
        }

        private ResearchUnlockBridgeConfig GetResearchUnlockBridgeConfig()
        {
            return Content != null && Content.Bootstrap != null ? Content.Bootstrap.researchUnlockBridge : null;
        }

        private PlayerResearchActionHandler CreatePlayerResearchActionHandler() =>
            CreatePlayerResearchActionHandler(SavePlayerResearchTransition);

        private PlayerResearchActionHandler CreateProductionResearchActionHandler(string projectId, bool paidStart = false)
        {
            var catalog = SaveService?.ResearchProjects;
            if (catalog == null)
                return projectId == RunSimulationConfig?.MvpFirstSessionObjective?.AnalysisResearchProjectId
                    ? CreatePlayerResearchActionHandler(SavePlayerResearchTransition, paidStart) : null;
            return catalog.TryProject(projectId, out var project)
                ? CreatePlayerResearchActionHandler(SavePlayerResearchTransition, paidStart, project) : null;
        }

        private PlayerResearchActionHandler CreatePlayerResearchActionHandler(Action saveTransition, bool paidStart = false,
            ResearchProjectCatalog.Project project = null)
        {
            var pending = GetResearchPendingScaffoldConfig();
            var eligibility = GetResearchCompletionEligibilityScaffoldConfig();
            if (project != null && project.Id != pending?.projectId && pending != null && eligibility != null)
            {
                pending = new ResearchPendingScaffoldConfig
                {
                    enabled = pending.enabled, ruleSourceId = pending.ruleSourceId,
                    slotId = project.SlotId, projectId = project.Id
                };
                eligibility = new ResearchCompletionEligibilityScaffoldConfig
                {
                    enabled = eligibility.enabled, ruleSourceId = eligibility.ruleSourceId,
                    projectId = project.Id, requiredProgressUnits = project.Timing.RequiredUnits
                };
            }
            return new PlayerResearchActionHandler(
                Save,
                pending,
                GetResearchProgressScaffoldConfig(),
                eligibility,
                GetResearchCompletionClaimScaffoldConfig(),
                GetResearchVerificationScaffoldConfig(),
                project?.Id ?? RunSimulationConfig?.MvpFirstSessionObjective?.AnalysisResearchProjectId,
                _restrictedActionGate,
                HasValidAdventurerRun,
                () => IsOnline,
                () => VerificationPending,
                saveTransition,
                stage => CommitPlayerResearchTransition(stage, paidStart),
                () => Save,
                () => SaveService?.RequiresCanonicalRecovery == true)
            {
                TimingRules = SaveService?.ResearchTiming,
                Project = project,
                PaidStartAllowed = () => IsNativePlay ? CanResearchNatively : SaveService?.CanStagePaidResearch == true,
                ProtectedResearchReserve = candidate => IsNativePlay ? Native.HeldBack(candidate) :
                    SaveService.ResearchProtectedReserve(candidate),
                AllowLocalMvpActions = true
            };
        }

        private PlayerResearchActionResult CommitPlayerResearchTransition(Func<SaveData, PlayerResearchActionResult> stage, bool paidStart)
        {
            if (_explicitSaveDeleteQuiesced || SaveService == null)
                return PlayerResearchActionHandler.PersistenceFailure(DetachedCanonicalSpatialMutation.ValidationFailedReason);
            Func<SaveData, PlayerResearchActionResult> change = candidate =>
            {
                var action = stage(candidate);
                if (action.Succeeded && action.StateChanged)
                    MvpFirstSessionObjectiveCompletionApplier.ApplyIfComplete(candidate, RunSimulationConfig, Content?.ProductionSpatialContent);
                return action;
            };
            return IsNativePlay ? RequestNativeResearch(change) : SaveService.CommitPlayerResearchTransition(Save, change, paidStart);
        }

        private bool HasValidAdventurerRun()
        {
            return RunHistoryState.HasCompletedAdventurerRun(Save?.runHistory);
        }

        private void SavePlayerResearchTransition()
        {
            MvpFirstSessionObjectiveCompletionApplier.ApplyIfComplete(
                Save, RunSimulationConfig, Content?.ProductionSpatialContent);
            SaveService?.Save(Save, SaveReason.StateChange);
        }

        private long GetActiveSessionElapsedSeconds()
        {
            long tickSeconds = Content != null && Content.Bootstrap != null ? Content.Bootstrap.tickSeconds : 0;
            if (_activeSessionTickCount <= 0 || tickSeconds <= 0)
            {
                return 0;
            }

            return _activeSessionTickCount > long.MaxValue / tickSeconds
                ? long.MaxValue
                : _activeSessionTickCount * tickSeconds;
        }

        private static bool IsUsablePersistedOfflineSummary(OfflineSummary summary)
        {
            return summary != null &&
                   (summary.RuleResolved ||
                    summary.DeterministicErrorCode != (int)OfflineSummaryErrorCode.None ||
                    !string.IsNullOrWhiteSpace(summary.RuleSourceIdUsed));
        }

        private OfflineSummary ResolveOfflineSummary()
        {
            return _offlineSummaryResolver != null
                ? _offlineSummaryResolver.Resolve(Save, Content != null && Content.Bootstrap != null ? Content.Bootstrap.timeRules : null)
                : new OfflineSummary { DeterministicErrorCode = (int)OfflineSummaryErrorCode.TimeRulesMissingOrInvalid };
        }

        public void RefreshStructureRuntimeLines()
        {
            if (Save?.structureRuntime == null)
            {
                PassiveManaLine = Content != null
                    ? Content.GetString(PassiveManaPresenter.UnavailableKey, string.Empty)
                    : string.Empty;
                return;
            }

            HeatLine = $"Heat: {Save.structureRuntime.Heat:0.00}";
            ManaLine = $"Mana: {Save.structureRuntime.ManaReserve:0.00}";
            TickLine = $"Tick: {Save.totalTicks}";
            RefreshCurrentHeatTierLine();
            RefreshPassiveManaLine();
        }

        private void RefreshPassiveManaLine()
        {
            Func<string, string> localize = key => Content != null
                ? Content.GetString(key, key)
                : key;
            PassiveManaRateSummary summary = _passiveManaService != null
                ? _passiveManaService.ResolveRate(Save, RunSimulationConfig)
                : null;
            IFormatProvider formatProvider = PassiveManaPresenter.ResolveFormatProvider(
                Content?.Strings?.language);
            PassiveManaLine = PassiveManaPresenter.Build(summary,
                Save?.structureRuntime?.ManaReserve ?? double.NaN,
                _passiveManaService != null ? _passiveManaService.ManaCapacity : double.NaN,
                formatProvider, localize);
        }

        private void RefreshOfflinePassiveManaLine()
        {
            Func<string, string> localize = key => Content != null
                ? Content.GetString(key, key)
                : key;
            if (Save?.timeProvenance?.Mode == TimeProvenance.PreciseMode) {
                OfflinePassiveManaLine = OfflinePassiveManaPresenter.BuildRecovery(
                    SaveService?.RecoveryReport, Save.structureRuntime.ManaReserve,
                    _passiveManaService != null ? _passiveManaService.ManaCapacity : double.NaN,
                    PassiveManaPresenter.ResolveFormatProvider(Content?.Strings?.language), localize);
                return;
            }
            OfflinePassiveManaLine = OfflinePassiveManaPresenter.Build(
                _latestOfflinePassiveManaResult,
                PassiveManaPresenter.ResolveFormatProvider(Content?.Strings?.language),
                localize);
        }

        public void RefreshRunLine()
        {
            RefreshCurrentHeatTierLine();
            int historyCount = Save?.runHistory?.RecentOutcomes != null ? Save.runHistory.RecentOutcomes.Length : 0;
            if (historyCount > 0)
            {
                if (_selectedRunHistoryIndex < 0)
                {
                    _selectedRunHistoryIndex = historyCount - 1;
                }
                else
                {
                    _selectedRunHistoryIndex = Mathf.Clamp(_selectedRunHistoryIndex, 0, historyCount - 1);
                }
            }
            else
            {
                _selectedRunHistoryIndex = -1;
            }

            const string historyFormatKey = "ui.run.history_position_format";
            string historyFormat = Content != null
                ? Content.GetString(historyFormatKey, historyFormatKey)
                : historyFormatKey;
            int selectedPosition = _selectedRunHistoryIndex >= 0 ? _selectedRunHistoryIndex + 1 : 0;
            RunHistoryLine = string.Equals(historyFormat, historyFormatKey, StringComparison.Ordinal)
                ? historyFormatKey
                : string.Format(historyFormat, selectedPosition, historyCount);

            RunOutcomeRecord outcome = GetSelectedRunOutcome();
            if (outcome == null)
            {
                RunLine = Content != null ? Content.GetString("ui.run.none", "ui.run.none") : "ui.run.none";
                RunBreakdownLine = string.Empty;
                RunFeedbackLine = string.Empty;
                RunLootLine = BuildLootLine(outcome);
                RunSurvivalLine = BuildSurvivalLine(outcome);
                RunExtractionLine = BuildExtractionLine(outcome);
                RunHeatCoolingLine = BuildHeatCoolingLine(outcome);
                RunHeatDeltaLine = BuildHeatDeltaLine(outcome);
                RunHeatApplicationLine = BuildHeatApplicationLine(outcome);
                RunAdventurerAttractionLine = BuildAdventurerAttractionLine(outcome);
                RunAdventurerInterestForecastLine = BuildAdventurerInterestForecastLine(outcome);
                RunAdventurerDemandBudgetLine = BuildAdventurerDemandBudgetLine(outcome);
                return;
            }

            string reason = Content != null ? Content.GetString(outcome.ReasonKey, outcome.ReasonKey) : outcome.ReasonKey;
            const string latestFormatKey = "ui.run.latest_format";
            string format = Content != null
                ? Content.GetString(latestFormatKey, latestFormatKey)
                : latestFormatKey;
            RunLine = string.Equals(format, latestFormatKey, StringComparison.Ordinal)
                ? latestFormatKey
                : string.Format(
                    format,
                    outcome.RunId,
                    outcome.Success,
                    outcome.Score,
                    reason);

            if (!outcome.HasBreakdown)
            {
                RunBreakdownLine = string.Empty;
            }
            else
            {
                const string breakdownFormatKey = "ui.run.breakdown_format";
                string breakdownFormat = Content != null
                    ? Content.GetString(breakdownFormatKey, breakdownFormatKey)
                    : breakdownFormatKey;
                RunBreakdownLine = string.Equals(breakdownFormat, breakdownFormatKey, StringComparison.Ordinal)
                    ? breakdownFormatKey
                    : string.Format(breakdownFormat, outcome.FinalChance, outcome.SuccessThresholdUsed);
            }

            string[] feedbackTags = outcome.FeedbackTagKeys ?? Array.Empty<string>();
            if (feedbackTags.Length == 0)
            {
                RunFeedbackLine = string.Empty;
                RunLootLine = BuildLootLine(outcome);
                RunSurvivalLine = BuildSurvivalLine(outcome);
                RunExtractionLine = BuildExtractionLine(outcome);
                RunHeatCoolingLine = BuildHeatCoolingLine(outcome);
                RunHeatDeltaLine = BuildHeatDeltaLine(outcome);
                RunHeatApplicationLine = BuildHeatApplicationLine(outcome);
                RunAdventurerAttractionLine = BuildAdventurerAttractionLine(outcome);
                RunAdventurerInterestForecastLine = BuildAdventurerInterestForecastLine(outcome);
                RunAdventurerDemandBudgetLine = BuildAdventurerDemandBudgetLine(outcome);
                return;
            }

            string[] localizedTags = new string[feedbackTags.Length];
            for (int i = 0; i < feedbackTags.Length; i++)
            {
                string key = feedbackTags[i] ?? string.Empty;
                localizedTags[i] = Content != null ? Content.GetString(key, key) : key;
            }

            const string feedbackFormatKey = "ui.run.feedback_format";
            string feedbackFormat = Content != null
                ? Content.GetString(feedbackFormatKey, feedbackFormatKey)
                : feedbackFormatKey;
            RunFeedbackLine = string.Equals(feedbackFormat, feedbackFormatKey, StringComparison.Ordinal)
                ? feedbackFormatKey
                : string.Format(feedbackFormat, string.Join(", ", localizedTags));
            RunLootLine = BuildLootLine(outcome);
            RunSurvivalLine = BuildSurvivalLine(outcome);
            RunExtractionLine = BuildExtractionLine(outcome);
            RunHeatCoolingLine = BuildHeatCoolingLine(outcome);
            RunHeatDeltaLine = BuildHeatDeltaLine(outcome);
            RunHeatApplicationLine = BuildHeatApplicationLine(outcome);
            RunAdventurerAttractionLine = BuildAdventurerAttractionLine(outcome);
            RunAdventurerInterestForecastLine = BuildAdventurerInterestForecastLine(outcome);
            RunAdventurerDemandBudgetLine = BuildAdventurerDemandBudgetLine(outcome);
        }


        private string BuildLootLine(RunOutcomeRecord outcome)
        {
            RunLootSummary loot = outcome != null ? outcome.LootSummary : null;
            if (loot == null)
            {
                return string.Empty;
            }

            const string lootFormatKey = "ui.run.loot_summary_format";
            if (Content == null)
            {
                return lootFormatKey;
            }

            string format = Content.GetString(lootFormatKey, lootFormatKey);
            if (string.Equals(format, lootFormatKey, StringComparison.Ordinal))
            {
                return lootFormatKey;
            }

            int itemCount = loot.GeneratedItemIds != null ? loot.GeneratedItemIds.Length : 0;
            return string.Format(format, loot.LootTableId, loot.ResolverSuccess, loot.ResolverErrorCode, loot.RollCount, itemCount, loot.TotalGeneratedWorldValue, loot.TotalGeneratedReserveCost, loot.TotalGeneratedTradeableWorldValue);
        }
        private string BuildSurvivalLine(RunOutcomeRecord outcome)
        {
            RunSurvivalSummary survival = outcome != null ? outcome.SurvivalSummary : null;
            if (survival == null)
            {
                return string.Empty;
            }

            const string survivalFormatKey = "ui.run.survival_summary_format";
            if (Content == null)
            {
                return survivalFormatKey;
            }

            string format = Content.GetString(survivalFormatKey, survivalFormatKey);
            if (string.Equals(format, survivalFormatKey, StringComparison.Ordinal))
            {
                return survivalFormatKey;
            }

            string summary = string.Format(format, survival.PartySize, survival.SurvivorCount, survival.DeathCount, survival.SurvivorRatio, survival.DeterministicSeed, survival.DeterministicErrorCode);
            string health = DevPanelEnabled ? RunPartyDiagnosticsPresenter.Build(outcome, Content.GetString) : string.Empty;
            return string.IsNullOrEmpty(health) ? summary : summary + "\n" + health;
        }
        private string BuildExtractionLine(RunOutcomeRecord outcome)
        {
            RunLootExtractionSummary extraction = outcome != null ? outcome.LootExtractionSummary : null;
            if (extraction == null)
            {
                return string.Empty;
            }

            const string formatKey = "ui.run.extraction_summary_format";
            if (Content == null)
            {
                return formatKey;
            }

            string format = Content.GetString(formatKey, formatKey);
            if (string.Equals(format, formatKey, StringComparison.Ordinal))
            {
                return formatKey;
            }

            int extractedCount = extraction.ExtractedItemIds != null ? extraction.ExtractedItemIds.Length : 0;
            int lostCount = extraction.LostItemIds != null ? extraction.LostItemIds.Length : 0;
            return string.Format(format, extraction.RuleResolved, extraction.DeterministicErrorCode, extraction.SurvivorRatioUsed, extraction.GeneratedItemCount, extractedCount, lostCount, extraction.TotalExtractedWorldValue, extraction.TotalExtractedReserveCost, extraction.TotalExtractedTradeableWorldValue);
        }

        private string BuildHeatCoolingLine(RunOutcomeRecord outcome)
        {
            RunLootHeatCoolingSummary cooling = outcome != null ? outcome.LootHeatCoolingSummary : null;
            if (cooling == null)
            {
                return string.Empty;
            }

            const string formatKey = "ui.run.heat_cooling_summary_format";
            if (Content == null)
            {
                return formatKey;
            }

            string format = Content.GetString(formatKey, formatKey);
            if (string.Equals(format, formatKey, StringComparison.Ordinal))
            {
                return formatKey;
            }

            return string.Format(format, cooling.RuleResolved, cooling.DeterministicErrorCode, cooling.ExtractedTradeableWorldValueUsed, cooling.CoolingPerTradeableWorldValueUsed, cooling.UnclampedHeatDelta, cooling.AppliedHeatDelta, cooling.HeatBeforeCooling, cooling.HeatAfterCooling);
        }

        private string BuildHeatDeltaLine(RunOutcomeRecord outcome)
        {
            RunHeatDeltaSummary heatDelta = outcome != null ? outcome.RunHeatDeltaSummary : null;
            if (heatDelta == null || !heatDelta.RuleResolved)
            {
                return string.Empty;
            }

            const string formatKey = "ui.run.heat_delta_summary_format";
            if (Content == null)
            {
                return formatKey;
            }

            string format = Content.GetString(formatKey, formatKey);
            if (string.Equals(format, formatKey, StringComparison.Ordinal))
            {
                return formatKey;
            }

            return string.Format(format, heatDelta.RuleResolved, heatDelta.DeterministicErrorCode, heatDelta.DeathHeatDelta, heatDelta.EliteDeathHeatDelta, heatDelta.MultipleDeathBonusDelta, heatDelta.SurvivorCoolingDelta, heatDelta.LootCoolingDelta, heatDelta.FinalHeatDelta, heatDelta.RuleSourceIdUsed);
        }

        private void RefreshCurrentHeatTierLine()
        {
            RunSimulationConfig config = _runSimulationService != null ? _runSimulationService.Config : null;
            double currentHeat = Save != null && Save.structureRuntime != null
                ? Save.structureRuntime.Heat
                : CurrentHeat;
            CurrentHeatTierSummary summary = CurrentHeatTierResolver.Resolve(config, currentHeat);
            const string formatKey = "ui.heat.current_tier_summary_format";
            if (Content == null)
            {
                CurrentHeatTierLine = formatKey;
                return;
            }

            string format = Content.GetString(formatKey, formatKey);
            CurrentHeatTierLine = string.Equals(format, formatKey, StringComparison.Ordinal)
                ? formatKey
                : string.Format(format, summary.RuleResolved, summary.DeterministicErrorCode, summary.CurrentHeat, summary.TierId, summary.TierMinimum, summary.TierMaximum, summary.IsAtTierMinimum, summary.IsAtTierMaximum, summary.RuleSourceIdUsed);
        }

        private string BuildHeatApplicationLine(RunOutcomeRecord outcome)
        {
            RunHeatApplicationSummary application = outcome != null ? outcome.RunHeatApplicationSummary : null;
            if (application == null || !application.RuleResolved)
            {
                return string.Empty;
            }

            const string formatKey = "ui.run.heat_application_summary_format";
            if (Content == null)
            {
                return formatKey;
            }

            string format = Content.GetString(formatKey, formatKey);
            if (string.Equals(format, formatKey, StringComparison.Ordinal))
            {
                return formatKey;
            }

            return string.Format(format, application.RuleResolved, application.DeterministicErrorCode, application.HeatBefore, application.AppliedDelta, application.HeatAfter, application.TierBefore, application.TierAfter, application.TierChanged, application.RuleSourceIdUsed);
        }

        private string BuildAdventurerAttractionLine(RunOutcomeRecord outcome)
        {
            RunAdventurerAttractionSummary attraction = outcome != null ? outcome.AdventurerAttractionSummary : null;
            if (attraction == null)
            {
                return string.Empty;
            }

            const string formatKey = "ui.run.adventurer_attraction_summary_format";
            if (Content == null)
            {
                return formatKey;
            }

            string format = Content.GetString(formatKey, formatKey);
            if (string.Equals(format, formatKey, StringComparison.Ordinal))
            {
                return formatKey;
            }

            return string.Format(format, attraction.RuleResolved, attraction.DeterministicErrorCode, attraction.ExtractedWorldValueUsed, attraction.AttractionPerExtractedWorldValueUsed, attraction.AttractionSignalValue);
        }

        private string BuildAdventurerInterestForecastLine(RunOutcomeRecord outcome)
        {
            RunAdventurerInterestForecastSummary forecast = outcome != null ? outcome.AdventurerInterestForecastSummary : null;
            if (forecast == null)
            {
                return string.Empty;
            }

            const string formatKey = "ui.run.adventurer_interest_forecast_summary_format";
            if (Content == null)
            {
                return formatKey;
            }

            string format = Content.GetString(formatKey, formatKey);
            if (string.Equals(format, formatKey, StringComparison.Ordinal))
            {
                return formatKey;
            }

            return string.Format(format, forecast.RuleResolved, forecast.DeterministicErrorCode, forecast.AttractionSignalUsed, forecast.ForecastInterestScore, forecast.ForecastBandId);
        }

        private string BuildAdventurerDemandBudgetLine(RunOutcomeRecord outcome)
        {
            RunAdventurerDemandBudgetSummary demandBudget = outcome != null ? outcome.AdventurerDemandBudgetSummary : null;
            if (demandBudget == null)
            {
                return string.Empty;
            }

            const string formatKey = "ui.run.adventurer_demand_budget_summary_format";
            if (Content == null)
            {
                return formatKey;
            }

            string format = Content.GetString(formatKey, formatKey);
            if (string.Equals(format, formatKey, StringComparison.Ordinal))
            {
                return formatKey;
            }

            return string.Format(format, demandBudget.RuleResolved, demandBudget.DeterministicErrorCode, demandBudget.ForecastInterestScoreUsed, demandBudget.ForecastBandIdUsed, demandBudget.DemandBudgetScore, demandBudget.DemandBudgetBandId);
        }

        private bool TryGetRunHistoryCount(out int historyCount)
        {
            historyCount = Save?.runHistory?.RecentOutcomes != null ? Save.runHistory.RecentOutcomes.Length : 0;
            if (historyCount <= 0)
            {
                _selectedRunHistoryIndex = -1;
                return false;
            }

            if (_selectedRunHistoryIndex < 0)
            {
                _selectedRunHistoryIndex = historyCount - 1;
            }
            else
            {
                _selectedRunHistoryIndex = Mathf.Clamp(_selectedRunHistoryIndex, 0, historyCount - 1);
            }
            return true;
        }

        private RunOutcomeRecord GetSelectedRunOutcome()
        {
            if (!TryGetRunHistoryCount(out _))
            {
                return null;
            }

            return Save.runHistory.RecentOutcomes[_selectedRunHistoryIndex];
        }

        private void HandleSimulationTick(long tickIndex)
        {
            if (_activeSessionTickCount < long.MaxValue)
            {
                _activeSessionTickCount += 1;
            }
            long researchTickSeconds = _configuredSimulationTickSeconds;
            ApplyConfiguredPlayerResearchActiveTick(researchTickSeconds,
                persistTransition: false);
            RefreshOfflineSummaryLines();
            _passiveManaService?.ApplyTick(Save, RunSimulationConfig, tickIndex);
            TickLine = $"Tick: {tickIndex}";
            ManaLine = Save?.structureRuntime != null
                ? $"Mana: {Save.structureRuntime.ManaReserve:0.00}"
                : "Mana: 0.00";
            RefreshPassiveManaLine();
            if (_activePlaySaveScheduler != null && _activePlaySaveScheduler.AdvanceTick() &&
                SaveService != null && Save != null)
            {
                SaveService.Save(Save, SaveReason.Periodic);
                const string periodicSaveKey = "ui.dev.save.periodic";
                SaveLine = Content != null
                    ? Content.GetString(periodicSaveKey, string.Empty)
                    : string.Empty;
            }
        }

        private void HandleTickTelemetry(long tickIndex)
        {
            Telemetry?.Track("tick_processed", $"{{\"tick\":{tickIndex}}}");
        }
    }
}
