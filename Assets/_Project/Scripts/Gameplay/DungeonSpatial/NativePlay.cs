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
        // The normal game, and the save of the system before this one. These two names protect the player's real folder and the
        // old save in it, so they are not tuning.
        internal const string NormalProduct = "Dungeon Lord", NormalSaveFile = "save_primary.json";
        /// <summary>Play in the Editor has a name and a folder of its own, beside the folder of the player.</summary>
        internal const string EditorProduct = "Dungeon Lord Editor";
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
            /// <summary>The first layouts to choose from for a new floor. Without them no floor can be laid out.</summary>
            internal FineFloorLayoutIntent[] FloorLayouts;
            internal SimulationClock Clock;
            /// <summary>The mana of a new dungeon. Without a value it is the one of the shared price file.</summary>
            internal double? StartingMana;
#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
            /// <summary>The test unlock: permits that a new dungeon has from the start. A release build does not contain it.</summary>
            internal string[] UnlockedResearch;
#endif
            internal bool IsComplete => Path != null && Inputs != null && Production != null && Limits != null && Acquisition != null &&
                RemovalPolicy != null && Floors != null && Manifest != null && StoreLimits != null && Saves != null && FirstRoom != null && Clock != null;
        }

        /// <summary>Why the dungeon does not play, and what the player can do about it.</summary>
        internal sealed class Trouble
        {
            internal string Reason, Diagnostic;
            /// <summary>An older copy that passed the full opening check. It is only offered, never used by itself.</summary>
            internal FineSaveCopy Copy;
            /// <summary>The save is valid, or there is none: only then may a new dungeon take its place.</summary>
            internal bool CanStartOver;
            /// <summary>The player has already decided to delete the save, and the game ended before that was finished.</summary>
            internal bool DeletionPending;
            /// <summary>The save is whole, but other rules wrote it. A new dungeon does not delete it: it is kept in a folder.</summary>
            internal bool KeepsSave;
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
        /// <summary>Set when the save opened, but its dungeon stopped at once.</summary>
        internal Trouble StartTrouble { get; private set; }
        /// <summary>Why the backup of this start could not be written. The dungeon plays all the same.</summary>
        internal string BackupDiagnostic { get; private set; }
        internal string SavePath { get; }
        internal bool IsClosed => closed;

        /// <summary>The name that the running game counts as, and the folder of its save.</summary>
        internal static string Product => Place(Application.productName, Application.persistentDataPath).Product;
        internal static string Folder => Place(Application.productName, Application.persistentDataPath).Folder;

        private static (string Product, string Folder) Place(string product, string folder) =>
#if UNITY_EDITOR
            PlaceInEditor(product, folder, Application.isBatchMode);

        /// <summary>Only somebody who presses Play in the Editor gets the folder of the Editor. An automatic run under the real
        /// name keeps it and is refused.</summary>
        internal static (string Product, string Folder) PlaceInEditor(string product, string folder, bool automatic) =>
            !automatic && IsNormalProduct(product) ? (EditorProduct, Path.Combine(Path.GetDirectoryName(Path.GetFullPath(folder)), EditorProduct)) :
#endif
            (product, folder);

        private static bool IsNormalProduct(string product) => string.Equals(product?.Trim(), NormalProduct, StringComparison.OrdinalIgnoreCase);

        /// <summary>The old save is never opened, by nobody. The real folder of the player belongs to the game alone: not to the
        /// Editor, a preview or an automatic run.</summary>
        internal static bool IsAllowed(string product, string savePath)
        {
            string file = Path.GetFileName(savePath);
            if (string.IsNullOrWhiteSpace(product) || !NativePreviewSettings.IsFileName(file) ||
                string.Equals(file, NormalSaveFile, StringComparison.OrdinalIgnoreCase)) return false;
            bool real = IsNormalProduct(product);
#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
            return !real;
#else
            return !real || !UnityEngine.Application.isBatchMode;
#endif
        }

        /// <summary>Opens the save, or creates it when there is none, and starts the dungeon. Null when that does not work;
        /// then nothing keeps running and the save is released.</summary>
        internal static NativePlay Open(Setup setup, out string reason, out string diagnostic)
        {
            var play = Open(setup, out var trouble);
            reason = play == null ? trouble.Reason : null; diagnostic = play == null ? trouble.Diagnostic : null;
            return play;
        }

        internal static NativePlay Open(Setup setup, out Trouble trouble)
        {
            trouble = null;
            string reason = null, diagnostic = null, path = null;
            ISpatialMigrationFileSystem files = null;
            FineStoreSession store = null;
            FineLiveDungeon live = null;
            WindowsSpatialMigrationFileSystem.Patience patience = null;
            try
            {
                if (setup?.IsComplete != true) { reason = RecoveryEpisode.ContextMismatch; return null; }
                if (!IsAllowed(Product, setup.Path)) { reason = NotAllowedReason; return null; }
                var preflight = SpatialMigrationFileSystemSelector.Evaluate(setup.Path);
                if (!preflight.IsSupported) { reason = preflight.Reason ?? NotOpenedReason; return null; }
                path = preflight.QualifiedActiveSavePath;
                files = preflight.FileSystem;
                // Timed saves have their own retries, so this ends directly before play starts.
                patience = (files as WindowsSpatialMigrationFileSystem)?.BePatient(setup.Saves.AccessAttempts, setup.Saves.AccessRetryMilliseconds);
                store = FineStoreSession.Acquire(path, files);
                bool isNew = !files.Exists(path) && !ExactCompleteSaveAtomicPersistence.HasFineRecoveryObligation(path, files,
                    setup.Limits.Canonical.Serialized.MaximumCollectionRecords);
                if (isNew)
                {
                    var initial = new SaveData();
#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
                    if (setup.UnlockedResearch?.Length > 0)
                        initial.completedResearch = new CompletedResearchState { ProjectIds = (string[])setup.UnlockedResearch.Clone() };
#endif
                    var created = NativeCanonicalSaveCreator.CreateFinePrecise(path, files, store, initial, setup.Production,
                        setup.Limits, setup.Acquisition, setup.Inputs, setup.Clock.CaptureUtc(), setup.Manifest, setup.Floors,
                        setup.StartingMana);
                    if (!created.IsSuccess) { reason = created.Reason ?? NotOpenedReason; return null; }
                }
                var context = NewContext(setup, path, files);
                var opened = DetachedCanonicalWriteAuthority.OpenFineBootstrap(path, files, context, setup.Limits, store);
                if (!opened.IsSuccess) { reason = opened.Reason ?? NotOpenedReason; return null; }
                string backup = null;
                Trouble stopped = null;
                live = opened.Session.NativeFineContinuation.BeginLive(setup.Saves, setup.Clock, (dungeon, document, receipt, records) =>
                {
                    // A dungeon that cannot go on is no good copy. The one before it stays, and is offered instead.
                    if (dungeon.Stopped != FineLiveDungeon.StopReason.None)
                        stopped = new Trouble { Reason = dungeon.StopMessageKey, Diagnostic = dungeon.Diagnostic, CanStartOver = true,
                            Copy = FindCopy(setup, path, files, document) };
                    else backup = BackUp(setup, path, files, store, document, receipt, records);
                    patience?.Dispose();
                });
                if (live == null) { reason = NotOpenedReason; return null; }
                var play = new NativePlay(setup, path, files, context, store, live, isNew) { BackupDiagnostic = backup, StartTrouble = stopped };
                live = null; store = null; // Both belong to the open save from here on.
                return play;
            }
            catch (FineStoreException error) { reason = error.Reason; diagnostic = error.ToString(); return null; }
            // Whatever goes wrong while a save opens counts as a save that does not open. The game shows it and goes on.
            catch (Exception error) { reason = NotOpenedReason; diagnostic = error.ToString(); return null; }
            finally
            {
                live?.Dispose();
                if (reason != null)
                {
                    Refused(patience, ref reason, ref diagnostic);
                    trouble = new Trouble { Reason = reason, Diagnostic = diagnostic };
                    if (store != null) Examine(trouble, setup, path, files);
                }
                store?.Dispose();
                patience?.Dispose();
            }
        }

        // The code below only knows that something did not work. The player can do more with the cause.
        private static void Refused(WindowsSpatialMigrationFileSystem.Patience patience, ref string reason, ref string diagnostic)
        {
            if (patience?.Refusal == null) return;
            diagnostic = "Refused by Windows: " + patience.Refusal + ". First reason: " + reason + (diagnostic == null ? "" : "\n" + diagnostic);
            reason = FineStoreReason.AccessDenied;
        }

        // What the player can do about a save that does not open. When only Windows refuses it now, or when it belongs to an
        // older version of the game, nothing is wrong with it, so nothing takes its place.
        private static void Examine(Trouble trouble, Setup setup, string path, ISpatialMigrationFileSystem files)
        {
            if (trouble.Reason == FineStoreReason.AccessDenied || trouble.Reason == RecoveryEpisode.ObsoleteDevelopmentSave) return;
            int evidence = setup.Limits.Canonical.Serialized.MaximumCollectionRecords;
            if (files is IFineStoreFileSystem fine && ExactCompleteSaveAtomicPersistence.IsSaveOfOtherRules(path, fine, NewContext(setup, path, files), evidence))
            {
                // Its older copies have the same rules or older ones, so none of them opens either.
                trouble.Reason = FineStoreReason.OtherRules;
                trouble.CanStartOver = trouble.KeepsSave = true;
                return;
            }
            trouble.DeletionPending = trouble.Reason == FineStoreReason.DeletionPending;
            trouble.CanStartOver = trouble.DeletionPending || ExactCompleteSaveAtomicPersistence.IsUnfinishedFineCreation(path, files, evidence);
            if (!trouble.CanStartOver) trouble.Copy = FindCopy(setup, path, files, null);
        }

        // The save before the newest one comes first: it is seconds old. The backup is from the last start of the game.
        private static FineSaveCopy FindCopy(Setup setup, string path, ISpatialMigrationFileSystem files, byte[] not)
        {
            if (!(files is IFineStoreFileSystem store)) return null;
            foreach (var kind in new[] { FineSaveCopy.Source.Previous, FineSaveCopy.Source.OpenedBackup })
            {
                var copy = ExactCompleteSaveAtomicPersistence.ReadFineCopy(path, store, kind);
                if (copy != null && (not == null || !copy.Document.AsSpan().SequenceEqual(not)) && DetachedCanonicalWriteAuthority.OpensFineCopy(
                    NewContext(setup, path, files, copy.RecordDirectory), setup.Limits, copy)) return copy;
            }
            return null;
        }

        private static string BackUp(Setup setup, string path, ISpatialMigrationFileSystem files, FineStoreSession store, byte[] document,
            FineAcceptedInputReceipt receipt, System.Collections.Generic.IReadOnlyCollection<string> records)
        {
            try
            {
                ExactCompleteSaveAtomicPersistence.KeepOpenedBackup(path, (IFineStoreFileSystem)files, store, document, receipt, records,
                    setup.StoreLimits.StoreFiles);
                return null;
            }
            // The save itself is fine, so a backup that does not work never keeps the player out.
            catch (Exception error) { return error.ToString(); }
        }

        /// <summary>Puts the copy that the player chose in the place of the save that does not open, and keeps that save. The
        /// copy is checked again first. Null when it worked; the dungeon is opened afterwards as usual.</summary>
        internal static string UseCopy(Setup setup, FineSaveCopy chosen, out string diagnostic) => WhileClosed(setup, out diagnostic, (path, files, store) =>
        {
            var copy = ExactCompleteSaveAtomicPersistence.ReadFineCopy(path, files, chosen.Kind);
            if (copy == null || !copy.Document.AsSpan().SequenceEqual(chosen.Document) || !DetachedCanonicalWriteAuthority.OpensFineCopy(
                NewContext(setup, path, files, copy.RecordDirectory), setup.Limits, copy)) return NotOpenedReason;
            ExactCompleteSaveAtomicPersistence.RestoreFineCopy(path, files, store, copy, setup.Limits.Canonical.Serialized.MaximumCollectionRecords);
            return null;
        });

        /// <summary>Deletes the save for a new dungeon, as the player confirmed: a valid save with its older copies, the rest of
        /// a deletion that was interrupted, or a creation that never finished. A whole save of other rules is not deleted but kept
        /// in a folder of its own. Anything else is refused and stays as it is.</summary>
        internal static string StartOver(Setup setup, out string diagnostic) => WhileClosed(setup, out diagnostic, (path, files, store) =>
        {
            int evidence = setup.Limits.Canonical.Serialized.MaximumCollectionRecords;
            string reason = null;
            if (files.Exists(FineStorePaths.Tombstone(path)))
                reason = DetachedCanonicalWriteAuthority.ResumeFineFolderSetDeletion(path, files, setup.StoreLimits, setup.Limits, store);
            else if (ExactCompleteSaveAtomicPersistence.IsUnfinishedFineCreation(path, files, evidence))
                ExactCompleteSaveAtomicPersistence.DiscardUnfinishedFineCreation(path, files, store, evidence);
            else if (NewContext(setup, path, files) is var context && ExactCompleteSaveAtomicPersistence.IsSaveOfOtherRules(path, files, context, evidence))
                ExactCompleteSaveAtomicPersistence.SetOtherRulesAside(path, files, store, context, setup.StoreLimits.StoreFiles, evidence);
            else reason = DetachedCanonicalWriteAuthority.DeleteFineFolderSet(path, files, NewContext(setup, path, files), setup.Limits, store);
            if (reason != null) return reason;
            // A draft names the layout it belongs to, so one that cannot be deleted now is never applied to the new dungeon.
            foreach (string draft in new[] { ".fine-starter-draft", ".fine-room-content-draft", ".fine-floor-layout-draft" })
                new FileDungeonDraftStore(path + draft, files, setup.Limits, null, null).Delete(null);
            return null;
        });

        private static string WhileClosed(Setup setup, out string diagnostic, Func<string, IFineStoreFileSystem, FineStoreSession, string> action)
        {
            diagnostic = null;
            string reason;
            WindowsSpatialMigrationFileSystem.Patience patience = null;
            FineStoreSession store = null;
            try
            {
                if (setup?.IsComplete != true) return RecoveryEpisode.ContextMismatch;
                if (!IsAllowed(Product, setup.Path)) return NotAllowedReason;
                var preflight = SpatialMigrationFileSystemSelector.Evaluate(setup.Path);
                if (!preflight.IsSupported) return preflight.Reason ?? NotOpenedReason;
                if (!(preflight.FileSystem is IFineStoreFileSystem files)) return FineStoreReason.DurabilityUnavailable;
                patience = (files as WindowsSpatialMigrationFileSystem)?.BePatient(setup.Saves.AccessAttempts, setup.Saves.AccessRetryMilliseconds);
                store = FineStoreSession.Acquire(preflight.QualifiedActiveSavePath, files);
                reason = action(preflight.QualifiedActiveSavePath, files, store);
            }
            catch (FineStoreException error) { reason = error.Reason; diagnostic = error.ToString(); }
            catch (Exception error) { reason = NotOpenedReason; diagnostic = error.ToString(); }
            finally { store?.Dispose(); patience?.Dispose(); }
            if (reason != null) Refused(patience, ref reason, ref diagnostic);
            return reason;
        }

        /// <summary>The fingerprints of the save that this closed save would become after so much play, for comparing one
        /// build with another. Nothing on disk changes. Null when the save does not open.</summary>
        internal static string[] PlayAhead(Setup setup, double seconds)
        {
            if (setup?.IsComplete != true || !IsAllowed(Product, setup.Path)) return null;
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

        private static DetachedCurrentTargetValidationContext NewContext(Setup setup, string path, ISpatialMigrationFileSystem files,
            string recordDirectory = null)
        {
            var inputs = setup.Inputs;
            var context = new DetachedCurrentTargetValidationContext(inputs.Compatibility, setup.Production,
                LegacyGameplayConfigurationContract.SerializeCanonical(inputs.Configuration), setup.Limits.Canonical,
                inputs.Occupancy, monsterRecovery: inputs.Monsters);
            context.BindRecoveryInputs(inputs);
            context.BindFineNative(setup.Manifest, contentPricing: setup.Acquisition, removalPolicy: setup.RemovalPolicy, floors: setup.Floors,
                rootLimits: new FineRootLimits(setup.StoreLimits, FineCodecBounds.From(setup.StoreLimits, setup.Limits)));
            context.BindFineStore(path, files, recordDirectory);
            return context;
        }

        /// <summary>The mana that research may not spend, because monsters need it to heal.</summary>
        internal long HeldBack(SaveData runtime) => MonsterContinuity.RequiredReserve(runtime.validatedCanonicalSpatialState,
            context.MonsterRecovery, runtime.monsterContinuity);

        internal sealed class BuildingState
        {
            internal readonly DetachedCompleteSaveValidationResult Owner;
            internal readonly Func<SavedSpatialFloor, FloorRouteEdge, CorridorContentAssignment, bool> Rebuilt;
            internal BuildingState(FineLiveDungeon.Picture shown, DetachedCurrentTargetValidationContext context)
            {
                Owner = FineNativeBootstrap.OwnerOf(shown.Runtime, shown.Investment, context);
                Rebuilt = FineNativeBootstrap.Rebuilt(shown.Placements, context);
            }
        }

        /// <summary>The dungeon as it is shown, for the building rules that both games share.</summary>
        internal BuildingState Building(FineLiveDungeon.Picture shown) => new BuildingState(shown, context);

        internal FineRoomEditor OpenRoomEditor() => new FineRoomEditor(SavePath, files, Live, context, setup.Limits);

        /// <summary>Builds the first room of an empty dungeon. It is free, and needs no draft.</summary>
        internal FineLiveDungeon.PlayerAction BuildFirstRoom()
        {
            return Live.Request(FineNativeBootstrap.PlayerActionKind.Starter, Action(FineStarterDraftJournal.Command(firstRoom.Copy(), 1)));
        }

        /// <summary>The first layouts that the player can choose for this floor.</summary>
        internal FineFloorLayoutIntent[] LayoutsFor(string floor) => setup.FloorLayouts?.Where(layout => layout.Room.FloorInstanceId == floor)
            .Select(layout => layout.Copy()).ToArray() ?? Array.Empty<FineFloorLayoutIntent>();

        /// <summary>The bytes of an action on the dungeon as it is shown now: a new floor's layout, or one change to its content.</summary>
        internal byte[] Action(FineFloorLayoutIntent layout) => Action(layout.Copy().Command(1));
        internal byte[] Action(FineRoomContentIntent change)
        {
            change = change.Copy();
            change.PriceIdentity = context.FineContentPricing?.Identity;
            return Action(change.Command(1));
        }

        private byte[] Action(DungeonDraftCommand command) => DungeonDraftFormat.Encode(new DungeonDraftJournal {
            FormatVersion = FineSuccessorRegistry.DraftJournal, DraftId = Guid.NewGuid().ToString("N"), BaselineFingerprint = Live.Latest.Layout,
            RuleIdentity = context.FineRecoveryDigest, PrefixSequence = 1, Commands = new[] { command } });

        /// <summary>A draft that is not saved yet. It belongs to the dungeon as it is, so nothing else is built meanwhile.</summary>
        internal bool HasDraft => files.Exists(SavePath + ".fine-room-content-draft");

        /// <summary>The next floor that can be built, or null when there is none.</summary>
        internal FloorConstructionProfile NextFloor(SaveData runtime)
        {
            var built = runtime.validatedCanonicalSpatialState?.Floors;
            return built?.Length > 0 && setup.Floors.Profiles.TryResolve(built.Max(floor => floor.FloorIndex) + 1, out var profile) ? profile : null;
        }

        /// <summary>One or more levels for a monster, bought outside the editor. Null when research has not opened them yet.</summary>
        internal FineRoomEditor.Affordability? AffordUpgrade(SaveData runtime, string assignment, int levels = 1)
        {
            var monster = runtime.monsterContinuity?.Records.SingleOrDefault(record => record.AssignmentId == assignment);
            return monster == null || monster.Level + levels > context.RecoveryInputs.ResearchProjects.MonsterLevelLimit(runtime.completedResearch) ? (FineRoomEditor.Affordability?)null :
                FineRoomEditor.AffordUpgrade(context.MonsterRecovery, runtime.validatedCanonicalSpatialState, monster,
                    runtime.structureRuntime.ManaReserve, HeldBack(runtime), levels);
        }

        /// <summary>A class for a monster, bought outside the editor. Null when the monster is not there or cannot become it.</summary>
        internal FineRoomEditor.Affordability? AffordClass(SaveData runtime, string assignment, string profile)
        {
            var monster = runtime.monsterContinuity?.Records.SingleOrDefault(record => record.AssignmentId == assignment);
            return monster == null || !context.MonsterRecovery.Progression.CanBecome(MonsterContinuity.Owned(runtime.validatedCanonicalSpatialState)
                .Single(item => item.Id == assignment).Option, monster.ActiveProfile, profile) ? (FineRoomEditor.Affordability?)null :
                FineRoomEditor.AffordClass(context.MonsterRecovery, runtime.validatedCanonicalSpatialState, monster, profile,
                    runtime.structureRuntime.ManaReserve, HeldBack(runtime));
        }

        /// <summary>Why this monster cannot become a boss where it is, or null.</summary>
        internal string BossRefusal(SaveData runtime, string assignment, string profile) =>
            MonsterContinuity.BossRefusal(runtime.validatedCanonicalSpatialState, assignment, profile, context.MonsterRecovery.Progression);

        /// <summary>The research that this class still needs, or null.</summary>
        internal ResearchProjectCatalog.Project MissingResearch(SaveData runtime, string profile) =>
            context.RecoveryInputs.ResearchProjects.Missing(profile, runtime.completedResearch);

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
