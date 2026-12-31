using System;
using System.Linq;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using UnityEngine;

namespace DungeonBuilder.M0
{
    // The game: the running native dungeon owns the save and the time.
    public partial class GameRoot
    {
        [Header("Native dungeon. The first one is only used by the preview and by tests")]
        public TextAsset nativePreviewJson;
        public TextAsset fineGeometryManifestJson;
        public TextAsset fineFirstRoomJson;
        public TextAsset fineFloorLayoutsJson;
        public TextAsset fineStoreLimitsJson;
        public TextAsset timedSaveJson;

        internal NativePlay Native { get; private set; }
        /// <summary>The published state of the running dungeon. <see cref="Save"/> always belongs to it.</summary>
        internal FineLiveDungeon.Picture NativePicture { get; private set; }
        internal bool IsNativePlay => SaveService?.NativePlay == true;
        /// <summary>Why the dungeon does not play and what the player can do. The recovery screen shows it.</summary>
        internal NativePlay.Trouble NativeTrouble { get; private set; }
        private NativePlay.Setup nativeSetup;
#if DUNGEON_LORD_NATIVE_PREVIEW
        private static bool RunsSpeedCheck => Environment.GetCommandLineArgs().Contains(NativePreviewSpeedCheck.Argument);
        private static bool RunsCrashCheck => Environment.GetCommandLineArgs().Contains(NativePreviewCrashCheck.Argument);
        private static bool RunsPictureCheck => Environment.GetCommandLineArgs().Contains(NativePreviewPictureCheck.Argument);
#endif

        // The old save file is never even named here: from now on the save service only knows the new one.
        private bool TryNativeSaveConfig(SaveConfig configured, out SaveConfig native)
        {
            native = null;
            string file = configured?.nativeFileName;
#if DUNGEON_LORD_NATIVE_PREVIEW
            var preview = NativePreviewSettings.Load(nativePreviewJson);
            if (preview?.ProductName != Application.productName) return false;
            file = RunsSpeedCheck ? preview.SpeedCheck.SaveFileName : RunsCrashCheck ? preview.CrashCheck.SaveFileName :
                RunsPictureCheck ? preview.PictureCheck.SaveFileName : preview.SaveFileName;
#endif
            if (file == null || !NativePlay.IsAllowed(NativePlay.Product, System.IO.Path.Combine(NativePlay.Folder, file)) ||
                !(configured?.endAfterSavedSeconds >= 1 && configured.endAfterSavedSeconds <= 60)) return false;
            native = JsonUtility.FromJson<SaveConfig>(JsonUtility.ToJson(configured));
            native.fileName = native.nativeFileName = file;
            return true;
        }

        private void EnsureNativeAssetsAssigned()
        {
#if UNITY_EDITOR
            var assigned = new System.Collections.Generic.List<string>();
            fineGeometryManifestJson = EnsureEditorFallbackAsset(fineGeometryManifestJson, nameof(fineGeometryManifestJson),
                "Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json", assigned);
            fineFirstRoomJson = EnsureEditorFallbackAsset(fineFirstRoomJson, nameof(fineFirstRoomJson), FineFirstRoom.ProductionPath, assigned);
            fineFloorLayoutsJson = EnsureEditorFallbackAsset(fineFloorLayoutsJson, nameof(fineFloorLayoutsJson), FineFloorLayouts.ProductionPath, assigned);
            fineStoreLimitsJson = EnsureEditorFallbackAsset(fineStoreLimitsJson, nameof(fineStoreLimitsJson),
                "Assets/_Project/Data/Production/Save/fine_store_limits.json", assigned);
            timedSaveJson = EnsureEditorFallbackAsset(timedSaveJson, nameof(timedSaveJson),
                "Assets/_Project/Data/Production/Save/timed_save.json", assigned);
#endif
        }

        private bool StartNativePlay(ContentAcquisitionEconomySnapshot acquisition, StructuralContentRemovalPolicySnapshot removalPolicy,
            TextAsset floorProfiles)
        {
            try
            {
                SaveService.NativeBuilding = () => Native == null ? null : Native.Building(NativePicture);
                var rules = recoveryRuntimeInputs.Bootstrap;
                ITimeSource utc = new SystemTimeSource();
                Func<double> monotonic = null;
#if UNITY_EDITOR
                if (editorRecoveryClockInjected) { utc = editorRecoveryUtc; monotonic = editorRecoveryMonotonic; }
#endif
                var storeLimits = FineStoreLimitsLoader.Load(fineStoreLimitsJson?.bytes).Limits;
                var firstRoom = FineFirstRoom.Load(fineFirstRoomJson?.bytes, out double startingMana);
                nativeSetup = new NativePlay.Setup {
                    Path = SaveService.SavePath, Inputs = recoveryRuntimeInputs, Production = Content.ProductionSpatialContent,
                    Limits = SaveSpatialMigrationLimits.ForNative(storeLimits), Acquisition = acquisition, RemovalPolicy = removalPolicy,
                    Floors = new FineFloorConstructionRules(floorProfiles?.bytes, architectureResearchNodesJson?.bytes,
                        architectureResearchTablesJson?.bytes, Content.ProductionSpatialContent, SaveSpatialMigrationLimits.Canonical),
                    Manifest = fineGeometryManifestJson?.bytes, FirstRoom = firstRoom,
                    FloorLayouts = FineFloorLayouts.Load(fineFloorLayoutsJson?.bytes),
                    StoreLimits = storeLimits,
                    StartingMana = startingMana,
#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
                    UnlockedResearch = NativePreviewSettings.Load(nativePreviewJson)?.UnlockedResearch,
#endif
                    Saves = TimedSaveSettingsLoader.Load(timedSaveJson?.bytes).Settings,
                    Clock = new SimulationClock(rules.tickSeconds, rules.timeRules.detectClockSkewSeconds, utc, monotonic)
                };
                return OpenNativePlay() && ShowOpenedNativePlay();
            }
            catch (Exception error) { return FailNativeStart(error); }
        }

        private bool FailNativeStart(Exception error)
        {
            CloseNativePlay(save: false);
            Native = null; Save = null;
            Logger.Error("Native start failed: " + error);
            SetBanner(NativeMessage(NativePlay.NotOpenedReason));
            return false;
        }

        // The game follows the dungeon that was just opened: the first one of this start, or one that takes its place.
        private bool ShowOpenedNativePlay()
        {
            try
            {
                if (Save != null)
                {
                    SetBanner(string.Empty);
                    SaveService.PublishNativeRuntime(NativePicture.Runtime);
                    ApplyNativePause();
                    return true;
                }
                _offlineSummaryResolver = new OfflineSummaryResolver(new SystemTimeSource());
                Telemetry = new TelemetryService(Logger);
                Kpi = new KpiService();
                HeatDecayPerTick = Content.HeatRuntime != null ? Math.Max(0d, Content.HeatRuntime.decayPerTick) : 0d;
                _selectedFloorIndex = 0; _selectedSlotIndex = 0;
                InitializeRunSimulationService();
                SaveService.CanonicalRuntimePublished += PublishCanonicalRuntime;
                Save = NativePicture.Runtime;
                PublishCanonicalRuntime(Save);
                foregroundApplicationFocused = Application.isFocused || Application.isBatchMode;
                ApplyNativePause();
                Logger.Info("Native dungeon started.");
#if DUNGEON_LORD_NATIVE_PREVIEW
                if (RunsSpeedCheck) gameObject.AddComponent<NativePreviewSpeedCheck>().Begin(this, NativePreviewSettings.Load(nativePreviewJson).SpeedCheck);
                if (RunsCrashCheck) gameObject.AddComponent<NativePreviewCrashCheck>().Begin(this, NativePreviewSettings.Load(nativePreviewJson).CrashCheck);
                if (RunsPictureCheck) gameObject.AddComponent<NativePreviewPictureCheck>().Begin(this, NativePreviewSettings.Load(nativePreviewJson).PictureCheck);
#endif
                return true;
            }
            catch (Exception error) { return FailNativeStart(error); }
        }

        private bool OpenNativePlay()
        {
            Native = NativePlay.Open(nativeSetup, out var trouble);
            NativeTrouble = trouble ?? Native.StartTrouble;
            if (NativeTrouble != null)
                Logger.Error("Native save " + (Native == null ? "not opened: " : "opened, but it does not play: ") + NativeTrouble.Reason +
                    (NativeTrouble.Diagnostic == null ? string.Empty : "\n" + NativeTrouble.Diagnostic));
            if (Native == null) { SetBanner(NativeMessage(NativeTrouble.Reason)); return false; }
            if (Native.BackupDiagnostic != null) Logger.Warn("No backup of this start: " + Native.BackupDiagnostic);
            NativePicture = Native.Live.Latest;
            return true;
        }

        // Every reason has a text for the player: its own, that of the save checks, or the general one.
        internal string NativeMessage(string reason) => reason == RecoveryEpisode.ObsoleteDevelopmentSave
            ? Content.GetString("ui.native.obsolete", "ui.native.obsolete") : Content.GetString(reason, null) ?? Content.GetString(Gd66MigrationReasonRegistry.PlayerLocalizationPrefix + reason, null) ??
            Content.GetString(NativePlay.NotOpenedMessageKey, NativePlay.NotOpenedMessageKey);

        private FineLiveDungeon.SaveTiming nativeSlowSave;

        /// <summary>The player closes the game. The last save has begun and the screen says so.</summary>
        internal bool NativeClosing { get; private set; }

        /// <summary>The last save did not work, and the player has not yet said what to do.</summary>
        internal bool NativeCloseFailed { get; private set; }
        private bool nativeEndsUnsaved;

        /// <summary>Asked on every frame after the player closed the window. Starts the last save, and is true when the program
        /// may end: everything is saved, or the player knows that it is not and ends the game all the same.</summary>
        internal bool NativeMayEnd()
        {
            if (Native == null || Native.IsClosed) return true;
            NativeClosing = true;
            Native.Live.BeginClose();
            bool saved = Native.Live.ClosedSaved;
            NativeCloseFailed = !saved && !nativeEndsUnsaved && Native.Live.CloseFinished;
            return saved || nativeEndsUnsaved;
        }

        /// <summary>The player's choice after <see cref="NativeCloseFailed"/>.</summary>
        internal void EndNativeUnsaved() => nativeEndsUnsaved = true;

        private void UpdateNativePlay()
        {
            Native.Live.Watch();
            if (!ReferenceEquals(Native.Live.SlowSave, nativeSlowSave))
            {
                nativeSlowSave = Native.Live.SlowSave;
                if (nativeSlowSave != null) Logger.Warn("A save took long: " + nativeSlowSave);
            }
            // Retry worked, so the dungeon that had stopped at its start plays.
            if (NativeTrouble != null && Native.Live.Status == FineLiveDungeon.State.Running) NativeTrouble = null;
            RefreshNativePicture();
        }

        /// <summary>Shows the newest picture of the running dungeon now.</summary>
        internal void RefreshNativePicture()
        {
            var latest = Native?.Live.Latest;
            if (latest == null || ReferenceEquals(latest, NativePicture)) return;
            bool panels = !ReferenceEquals(latest.Runtime, NativePicture.Runtime);
            NativePicture = latest;
            if (panels) SaveService.PublishNativeRuntime(latest.Runtime);
        }

        /// <summary>A start or a claim of research that the dungeon has not finished saving yet, or the last one.</summary>
        internal FineLiveDungeon.PlayerAction NativeResearch { get; private set; }

        // The dungeon starts and claims research itself. The answer follows when it is saved.
        private PlayerResearchActionResult RequestNativeResearch(Func<SaveData, PlayerResearchActionResult> stage)
        {
            if (Native == null || Native.IsClosed || NativeResearch != null && !Native.Live.Settled(NativeResearch))
                return new PlayerResearchActionResult { FeedbackLocalizationKey = NativeResearch?.MessageKey ?? FineLiveReason.Stopped };
            NativeResearch = Native.Live.Request(FineNativeBootstrap.PlayerActionKind.Research, research: stage);
            return new PlayerResearchActionResult { FeedbackLocalizationKey = NativeResearch.Reason ?? NativeResearch.MessageKey };
        }

        /// <summary>Whether research may start or be claimed now. The dungeon asks it again when it does so.</summary>
        private bool CanResearchNatively => Native != null && !Native.IsClosed && Native.Live.Stopped == FineLiveDungeon.StopReason.None;

        /// <summary>Continues after the dungeon has stopped. A background thread that failed cannot go on, so then the
        /// save is opened again from its last saved state.</summary>
        internal void RetryNativePlay()
        {
            if (Native == null) { ReopenNativePlay(); return; }
            if (Native.Live.Stopped != FineLiveDungeon.StopReason.ThreadFailed) { Native.Live.Retry(); return; }
            var ended = Native;
            ended.Dispose();
            if (!OpenNativePlay()) { Native = ended; return; } // The screen still says that play has stopped, and Retry stays.
            ShowOpenedNativePlay();
        }

        /// <summary>The player chose the older copy, which <see cref="NativeTrouble"/> offers.</summary>
        internal bool UseNativeCopy()
        {
            var copy = NativeTrouble?.Copy;
            if (copy == null) return false;
            CloseNativePlay(save: false);
            string reason = NativePlay.UseCopy(nativeSetup, copy, out string diagnostic);
            return ReopenNativePlay(reason, diagnostic);
        }

        /// <summary>The player confirmed that the dungeon may be deleted for a new one. A refusal keeps it.</summary>
        internal bool StartNewNativeDungeon()
        {
            if (nativeSetup == null || NativeTrouble != null && !NativeTrouble.CanStartOver) return false;
            CloseNativePlay(save: NativeTrouble == null);
            string reason = NativePlay.StartOver(nativeSetup, out string diagnostic);
            return ReopenNativePlay(reason, diagnostic);
        }

        // Opens what is there now. When the change before it was refused, that is still the old save.
        private bool ReopenNativePlay(string refused = null, string diagnostic = null)
        {
            bool first = Save == null;
            if (refused != null) Logger.Error("Native save not changed: " + refused + (diagnostic == null ? string.Empty : "\n" + diagnostic));
            if (!OpenNativePlay() || !ShowOpenedNativePlay()) return false;
            if (first) GoHomeStub();
            // The text about the save that did not open is over now.
            SetBanner(refused == null ? string.Empty : NativeMessage(refused));
            return refused == null;
        }

        private void ApplyNativePause()
        {
            if (Native == null || Native.IsClosed || NativeClosing) return;
            bool pause = foregroundApplicationPaused || !foregroundApplicationFocused || !isActiveAndEnabled;
            PauseLine = pause ? "Pause: Paused" : "Pause: Running";
            if (pause) Native.Live.Pause(); else Native.Live.Resume();
        }

#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
        /// <summary>The sizes of the figures that a play test can choose from (owner decision 2026-12-28).</summary>
        internal float[] PreviewFigureScales => NativePreviewSettings.Load(nativePreviewJson)?.FigureScales;

        /// <summary>More mana for a play test (owner decision 2026-12-28). It is saved like every other action.</summary>
        internal FineLiveDungeon.PlayerAction RefillPreviewMana()
        {
            return Native.Live.Request(FineNativeBootstrap.PlayerActionKind.Research, research: runtime =>
            {
                runtime.structureRuntime.ManaReserve = Math.Max(runtime.structureRuntime.ManaReserve, _passiveManaService.ManaCapacity(runtime));
                return new PlayerResearchActionResult { Succeeded = true, StateChanged = true };
            });
        }

        /// <summary>Finishes all running research for a play test, the way that time away does (owner decision 2026-12-31). The player
        /// still claims it.</summary>
        internal FineLiveDungeon.PlayerAction FinishPreviewResearch()
        {
            var inputs = recoveryRuntimeInputs;
            return Native.Live.Request(FineNativeBootstrap.PlayerActionKind.Research, research: runtime => FinishPreviewResearch(runtime, inputs));
        }

        internal static PlayerResearchActionResult FinishPreviewResearch(SaveData runtime, RecoveryRuntimeInputs inputs)
        {
            var running = new[] { runtime.researchProgress, runtime.researchBlueprint?.Progress }.Where(item => item?.CompletionPending == false).ToArray();
            if (running.Length == 0) return new PlayerResearchActionResult { FeedbackLocalizationKey = "ui.native.preview.no_research" };
            foreach (var progress in running)
                if (DetachedCanonicalWriteAuthority.SettleResearchAbsence(progress, inputs, runtime.livingDungeon.Scheduler.ClosedThrough,
                        (long)inputs.Bootstrap.tickSeconds * inputs.TwoFloor.UnitsPerSecond, long.MaxValue) is string reason)
                    return new PlayerResearchActionResult { FeedbackLocalizationKey = reason };
            return new PlayerResearchActionResult { Succeeded = true, StateChanged = true };
        }

        /// <summary>For a play test: everybody knows the dungeon as it is now, or nobody does.</summary>
        internal FineLiveDungeon.PlayerAction ChangePreviewReports() => Native.Live.Request(FineNativeBootstrap.PlayerActionKind.PreviewReports,
            System.Text.Encoding.ASCII.GetBytes((NativePicture?.Told?.Returned > 0 ? 0 : NativePreviewSettings.Load(nativePreviewJson).KnownReports)
                .ToString(System.Globalization.CultureInfo.InvariantCulture)));

        /// <summary>Closes the dungeon and plays on from its save, or from a copy of another one, in memory only:
        /// see <see cref="NativePlay.PlayAhead"/>.</summary>
        internal double NativeCloseMs { get; private set; }
        internal string[] CloseAndPlayAhead(double seconds, string copy = null)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            CloseNativePlay(save: true);
            NativeCloseMs = watch.Elapsed.TotalMilliseconds;
            nativeSetup.Path = copy ?? nativeSetup.Path;
            return NativePlay.PlayAhead(nativeSetup, seconds);
        }
#endif

        /// <summary>Every way out ends here: first the dungeon, then its save.</summary>
        private bool CloseNativePlay(bool save)
        {
            if (Native == null) return true;
            if (!save) { Native.Dispose(); return true; }
            if (Native.Close()) return true;
            Logger?.Warn("The last moments of native play were not saved.");
            return false;
        }

        private void QuitNativePlay()
        {
            bool saved = CloseNativePlay(save: true);
            // Never while a save may still be under way that the player does not know about.
            if (saved || nativeEndsUnsaved) NativeQuit.EndWithin(Content.BuildConfig.save.endAfterSavedSeconds);
        }

        private void OnDestroy() => CloseNativePlay(save: true);
    }
}
