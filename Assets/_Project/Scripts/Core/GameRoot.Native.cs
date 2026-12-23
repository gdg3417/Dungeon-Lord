using System;
using System.Linq;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using UnityEngine;

namespace DungeonBuilder.M0
{
    // The native preview: the same start and the same screens, but the running native dungeon owns the save.
    public partial class GameRoot
    {
        [Header("Native preview (never used by the normal game)")]
        public TextAsset nativePreviewJson;
        public TextAsset fineGeometryManifestJson;
        public TextAsset fineFirstRoomJson;
        public TextAsset fineStoreLimitsJson;
        public TextAsset timedSaveJson;

        internal NativePlay Native { get; private set; }
        /// <summary>The published state of the running dungeon. <see cref="Save"/> always belongs to it.</summary>
        internal FineLiveDungeon.Picture NativePicture { get; private set; }
        internal bool IsNativePlay => SaveService?.NativePlay == true;
        private NativePlay.Setup nativeSetup;
#if UNITY_EDITOR
        private bool editorNativeRequested;
        /// <summary>Lets a scene test with its own save file and product name start the native dungeon.</summary>
        internal void RequestNativePlayForTests()
        {
            if (editorRecoveryStartEntered || SaveService != null) throw new InvalidOperationException(NativePlay.NotAllowedReason);
            editorNativeRequested = true;
        }
#endif
        private bool StartsNative =>
#if DUNGEON_LORD_NATIVE_PREVIEW
            true;
#elif UNITY_EDITOR
            editorNativeRequested;
#else
            false;
#endif

#if DUNGEON_LORD_NATIVE_PREVIEW
        private static bool RunsSpeedCheck => Environment.GetCommandLineArgs().Contains(NativePreviewSpeedCheck.Argument);
#endif

        // The save file of the normal game is never even named in native play.
        private bool TryNativeSaveConfig(SaveConfig normal, out SaveConfig native)
        {
            native = null;
            string file, product;
#if DUNGEON_LORD_NATIVE_PREVIEW
            var preview = NativePreviewSettings.Load(nativePreviewJson);
            file = RunsSpeedCheck ? preview?.SpeedCheck.SaveFileName : preview?.SaveFileName; product = preview?.ProductName;
#else
            file = normal?.fileName; product = Application.productName;
#endif
            if (file == null || product != Application.productName ||
                !NativePlay.IsAllowed(product, System.IO.Path.Combine(Application.persistentDataPath, file))) return false;
            native = normal == null ? new SaveConfig() : JsonUtility.FromJson<SaveConfig>(JsonUtility.ToJson(normal));
            native.fileName = file;
            return true;
        }

        private void EnsureNativeAssetsAssigned()
        {
#if UNITY_EDITOR
            if (!StartsNative) return;
            var assigned = new System.Collections.Generic.List<string>();
            fineGeometryManifestJson = EnsureEditorFallbackAsset(fineGeometryManifestJson, nameof(fineGeometryManifestJson),
                "Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json", assigned);
            fineFirstRoomJson = EnsureEditorFallbackAsset(fineFirstRoomJson, nameof(fineFirstRoomJson), FineFirstRoom.ProductionPath, assigned);
            fineStoreLimitsJson = EnsureEditorFallbackAsset(fineStoreLimitsJson, nameof(fineStoreLimitsJson),
                "Assets/_Project/Data/Production/Save/fine_store_limits.json", assigned);
            timedSaveJson = EnsureEditorFallbackAsset(timedSaveJson, nameof(timedSaveJson),
                "Assets/_Project/Data/Production/Save/timed_save.json", assigned);
#endif
        }

        private bool StartNativePlay(ContentAcquisitionEconomySnapshot acquisition, StructuralContentRemovalPolicySnapshot removalPolicy,
            TextAsset floorProfiles)
        {
            // This start owns no foreground clock: the dungeon keeps its own time.
            TimeService = null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            qualificationObservationOwner = null; qualificationClockControl = null;
#endif
            try
            {
                SaveService.BeginNativePlay();
                var rules = recoveryRuntimeInputs.Bootstrap;
                ITimeSource utc = new SystemTimeSource();
                Func<double> monotonic = null;
#if UNITY_EDITOR
                if (editorRecoveryClockInjected) { utc = editorRecoveryUtc; monotonic = editorRecoveryMonotonic; }
#endif
                nativeSetup = new NativePlay.Setup {
                    Path = SaveService.SavePath, Inputs = recoveryRuntimeInputs, Production = Content.ProductionSpatialContent,
                    Limits = SaveSpatialMigrationLimits, Acquisition = acquisition, RemovalPolicy = removalPolicy,
                    Floors = new FineFloorConstructionRules(floorProfiles?.bytes, architectureResearchNodesJson?.bytes,
                        architectureResearchTablesJson?.bytes, Content.ProductionSpatialContent, SaveSpatialMigrationLimits.Canonical),
                    Manifest = fineGeometryManifestJson?.bytes, FirstRoom = FineFirstRoom.Load(fineFirstRoomJson?.bytes),
                    StoreLimits = FineStoreLimitsLoader.Load(fineStoreLimitsJson?.bytes).Limits,
                    StartingMana = (NativePreviewSettings.Load(nativePreviewJson) ??
                        throw new System.IO.InvalidDataException(NativePreviewSettings.InvalidReason)).StartingMana,
                    Saves = TimedSaveSettingsLoader.Load(timedSaveJson?.bytes).Settings,
                    Clock = new SimulationClock(rules.tickSeconds, rules.timeRules.detectClockSkewSeconds, utc, monotonic)
                };
                if (!OpenNativePlay()) return false;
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
                Logger.Info("Native preview started.");
#if DUNGEON_LORD_NATIVE_PREVIEW
                if (RunsSpeedCheck) gameObject.AddComponent<NativePreviewSpeedCheck>().Begin(this, NativePreviewSettings.Load(nativePreviewJson).SpeedCheck);
#endif
                return true;
            }
            catch (Exception error)
            {
                CloseNativePlay(save: false);
                Save = null;
                Logger.Error("Native start failed: " + error);
                SetBanner(NativeMessage(NativePlay.NotOpenedReason));
                return false;
            }
        }

        private bool OpenNativePlay()
        {
            Native = NativePlay.Open(nativeSetup, out string reason, out string diagnostic);
            if (Native == null)
            {
                Logger.Error("Native save not opened: " + reason + (diagnostic == null ? string.Empty : "\n" + diagnostic));
                SetBanner(NativeMessage(reason));
                return false;
            }
            NativePicture = Native.Live.Latest;
            return true;
        }

        // Every reason has a text for the player: its own, that of the save checks, or the general one.
        internal string NativeMessage(string reason) =>
            Content.GetString(reason, null) ?? Content.GetString(Gd66MigrationReasonRegistry.PlayerLocalizationPrefix + reason, null) ??
            Content.GetString(NativePlay.NotOpenedMessageKey, NativePlay.NotOpenedMessageKey);

        private void UpdateNativePlay()
        {
            Native.Live.Watch();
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

        /// <summary>Continues after the dungeon has stopped. A background thread that failed cannot go on, so then the
        /// save is opened again from its last saved state.</summary>
        internal void RetryNativePlay()
        {
            if (Native == null) return;
            if (Native.Live.Stopped != FineLiveDungeon.StopReason.ThreadFailed) { Native.Live.Retry(); return; }
            var ended = Native;
            ended.Dispose();
            if (!OpenNativePlay()) { Native = ended; return; } // The screen still says that play has stopped, and Retry stays.
            SetBanner(string.Empty);
            SaveService.PublishNativeRuntime(NativePicture.Runtime);
            ApplyNativePause();
        }

        private void ApplyNativePause()
        {
            if (Native == null || Native.IsClosed) return;
            bool pause = foregroundApplicationPaused || !foregroundApplicationFocused || !isActiveAndEnabled;
            PauseLine = pause ? "Pause: Paused" : "Pause: Running";
            if (pause) Native.Live.Pause(); else Native.Live.Resume();
        }

#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
        /// <summary>Closes the dungeon and plays on from its save, or from a copy of another one, in memory only:
        /// see <see cref="NativePlay.PlayAhead"/>.</summary>
        internal string[] CloseAndPlayAhead(double seconds, string copy = null)
        {
            CloseNativePlay(save: true);
            nativeSetup.Path = copy ?? nativeSetup.Path;
            return NativePlay.PlayAhead(nativeSetup, seconds);
        }
#endif

        /// <summary>Every way out ends here: first the dungeon, then its save.</summary>
        private void CloseNativePlay(bool save)
        {
            if (Native == null) return;
            if (!save) Native.Dispose();
            else if (!Native.Close()) Logger?.Warn("The last moments of native play were not saved.");
        }

        private void OnDestroy() => CloseNativePlay(save: true);
    }
}
