using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>
    /// The open native save of the preview and its running dungeon. It is the only production entry to the native system:
    /// a normal game build cannot open one, and neither the product nor the save file of the normal game is ever accepted.
    /// Every way out ends the dungeon first and releases the save after that, also when opening fails halfway.
    /// </summary>
    internal sealed class NativePlay : IDisposable
    {
        // The normal game. These two names protect the player's real save, so they are not tuning.
        internal const string NormalProduct = "Dungeon Lord", NormalSaveFile = "save_primary.json";
        internal const string NotAllowedReason = "native.play.not_allowed";
        internal const string NotOpenedReason = "native.play.not_opened";
        internal const string NotOpenedMessageKey = "ui.native.not_opened";

        /// <summary>Everything a native save is played with. The caller has validated all of it.</summary>
        internal sealed class Setup
        {
            internal string Path;
            internal RecoveryRuntimeInputs Inputs;
            internal ProductionSpatialContentSnapshot Production;
            internal SaveSpatialMigrationLimitsProfile Limits;
            internal Economy.ContentAcquisitionEconomySnapshot Acquisition;
            internal StructuralContentRemovalPolicySnapshot RemovalPolicy;
            internal FineFloorConstructionRules Floors;
            internal byte[] Manifest;
            internal FineStoreLimits StoreLimits;
            internal TimedSaveSettings Saves;
            internal FineStarterIntent FirstRoom;
            internal SimulationClock Clock;
            /// <summary>The mana of a new dungeon. Without a value it is the one of the shared price file.</summary>
            internal double? StartingMana;
            internal bool IsComplete => Path != null && Inputs != null && Production != null && Limits != null && Acquisition != null &&
                RemovalPolicy != null && Floors != null && Manifest != null && StoreLimits != null && Saves != null && FirstRoom != null && Clock != null;
        }

        private readonly Setup setup;
        private readonly ISpatialMigrationFileSystem files;
        private readonly DetachedCurrentTargetValidationContext context;
        private readonly FineStoreSession store;
        private readonly FineStarterIntent firstRoom;
        private bool closed;

        private NativePlay(Setup setup, string path, ISpatialMigrationFileSystem files, DetachedCurrentTargetValidationContext context,
            FineStoreSession store, FineLiveDungeon live, bool isNew)
        {
            this.setup = setup; SavePath = path; this.files = files; this.context = context; this.store = store;
            firstRoom = setup.FirstRoom.Copy();
            Live = live; IsNew = isNew;
        }

        internal FineLiveDungeon Live { get; }
        internal bool IsNew { get; }
        internal string SavePath { get; }
        internal bool IsClosed => closed;

        internal static bool IsAllowed(string product, string savePath)
        {
#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
            return !string.IsNullOrWhiteSpace(product) && !string.Equals(product.Trim(), NormalProduct, StringComparison.OrdinalIgnoreCase) &&
                NativePreviewSettings.IsFileName(Path.GetFileName(savePath)) &&
                !string.Equals(Path.GetFileName(savePath), NormalSaveFile, StringComparison.OrdinalIgnoreCase);
#else
            return false;
#endif
        }

        /// <summary>Opens the save, or creates it when there is none, and starts the dungeon. Null when that does not work;
        /// then nothing keeps running and the save is released.</summary>
        internal static NativePlay Open(Setup setup, out string reason, out string diagnostic)
        {
            reason = diagnostic = null;
            FineStoreSession store = null;
            FineLiveDungeon live = null;
            WindowsSpatialMigrationFileSystem.Patience patience = null;
            try
            {
                if (setup?.IsComplete != true) { reason = RecoveryEpisode.ContextMismatch; return null; }
                if (!IsAllowed(Application.productName, setup.Path)) { reason = NotAllowedReason; return null; }
                var preflight = SpatialMigrationFileSystemSelector.Evaluate(setup.Path);
                if (!preflight.IsSupported) { reason = preflight.Reason ?? NotOpenedReason; return null; }
                string path = preflight.QualifiedActiveSavePath;
                var files = preflight.FileSystem;
                // Timed saves have their own retries, so this ends when the save is open.
                patience = (files as WindowsSpatialMigrationFileSystem)?.BePatient(setup.Saves.AccessAttempts, setup.Saves.AccessRetryMilliseconds);
                store = FineStoreSession.Acquire(path, files);
                bool isNew = !files.Exists(path) && !ExactCompleteSaveAtomicPersistence.HasFineRecoveryObligation(path, files,
                    setup.Limits.Canonical.Serialized.MaximumCollectionRecords);
                if (isNew)
                {
                    var created = NativeCanonicalSaveCreator.CreateFinePrecise(path, files, store, new SaveData(), setup.Production,
                        setup.Limits, setup.Acquisition, setup.Inputs, setup.Clock.CaptureUtc(), setup.Manifest, setup.Floors,
                        setup.StartingMana);
                    if (!created.IsSuccess) { reason = created.Reason ?? NotOpenedReason; return null; }
                }
                var context = NewContext(setup, path, files);
                var opened = DetachedCanonicalWriteAuthority.OpenFineBootstrap(path, files, context, setup.Limits, store);
                if (!opened.IsSuccess) { reason = opened.Reason ?? NotOpenedReason; return null; }
                patience?.Dispose();
                live = opened.Session.NativeFineContinuation.BeginLive(setup.Saves, setup.Clock);
                if (live == null) { reason = NotOpenedReason; return null; }
                var play = new NativePlay(setup, path, files, context, store, live, isNew);
                live = null; store = null; // Both belong to the open save from here on.
                return play;
            }
            catch (FineStoreException error) { reason = error.Reason; diagnostic = error.ToString(); return null; }
            // Whatever goes wrong while a save opens counts as a save that does not open. The game shows it and goes on.
            catch (Exception error) { reason = NotOpenedReason; diagnostic = error.ToString(); return null; }
            finally
            {
                live?.Dispose();
                store?.Dispose();
                patience?.Dispose();
                // The code below only knows that something did not work. The player can do more with the cause.
                if (reason != null && patience?.Refusal != null)
                {
                    diagnostic = "Refused by Windows: " + patience.Refusal + ". First reason: " + reason + (diagnostic == null ? "" : "\n" + diagnostic);
                    reason = FineStoreReason.AccessDenied;
                }
            }
        }

        /// <summary>The fingerprints of the save that this closed save would become after so much play, for comparing one
        /// build with another. Nothing on disk changes. Null when the save does not open.</summary>
        internal static string[] PlayAhead(Setup setup, double seconds)
        {
            if (setup?.IsComplete != true || !IsAllowed(Application.productName, setup.Path)) return null;
            var preflight = SpatialMigrationFileSystemSelector.Evaluate(setup.Path);
            if (!preflight.IsSupported) return null;
            string path = preflight.QualifiedActiveSavePath;
            using (var store = FineStoreSession.Acquire(path, preflight.FileSystem))
            {
                var opened = DetachedCanonicalWriteAuthority.OpenFineBootstrap(path, preflight.FileSystem,
                    NewContext(setup, path, preflight.FileSystem), setup.Limits, store);
                var ahead = opened.IsSuccess ? opened.Session.NativeFineContinuation.PlayAhead(checked((long)(seconds * 1000d))) : null;
                return ahead?.Records.Select(record => SpatialContractSha256.Compute(record.Bytes)).OrderBy(value => value, StringComparer.Ordinal)
                    .Prepend(SpatialContractSha256.Compute(ahead.Document)).ToArray();
            }
        }

        private static DetachedCurrentTargetValidationContext NewContext(Setup setup, string path, ISpatialMigrationFileSystem files)
        {
            var inputs = setup.Inputs;
            var context = new DetachedCurrentTargetValidationContext(inputs.Compatibility, setup.Production,
                LegacyGameplayConfigurationContract.SerializeCanonical(inputs.Configuration), setup.Limits.Canonical,
                inputs.Occupancy, monsterRecovery: inputs.Monsters);
            context.BindRecoveryInputs(inputs);
            context.BindFineNative(setup.Manifest, contentPricing: setup.Acquisition, removalPolicy: setup.RemovalPolicy, floors: setup.Floors,
                rootLimits: new FineRootLimits(setup.StoreLimits, FineCodecBounds.From(setup.StoreLimits, setup.Limits)));
            context.BindFineStore(path, files);
            return context;
        }

        internal FineRoomEditor OpenRoomEditor() => new FineRoomEditor(SavePath, files, Live, context, setup.Limits);

        /// <summary>Builds the first room of an empty dungeon. It costs what the building rules say, and needs no draft.</summary>
        internal FineLiveDungeon.PlayerAction BuildFirstRoom()
        {
            var journal = new DungeonDraftJournal { FormatVersion = FineSuccessorRegistry.DraftJournal, DraftId = Guid.NewGuid().ToString("N"),
                BaselineFingerprint = Live.Latest.Layout, RuleIdentity = context.FineRecoveryDigest, PrefixSequence = 1,
                Commands = new[] { FineStarterDraftJournal.Command(firstRoom.Copy(), 1) } };
            return Live.Request(FineNativeBootstrap.PlayerActionKind.Starter, DungeonDraftFormat.Encode(journal));
        }

        /// <summary>Saves, ends the dungeon and then releases the save. True when everything is saved.</summary>
        internal bool Close()
        {
            if (closed) return true;
            closed = true;
            bool saved = false;
            try { saved = Live.Close(); }
            finally { store.Dispose(); }
            return saved;
        }

        /// <summary>The way out after an error: ends the dungeon without waiting for a last save.</summary>
        public void Dispose()
        {
            if (closed) return;
            closed = true;
            try { Live.Dispose(); }
            finally { store.Dispose(); }
        }
    }
}
