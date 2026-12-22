using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Timed saves for the native dungeon (design 2026-12-22): the running dungeon and the build of one complete save.
    // Nothing here writes a file.
    internal static partial class FineNativeBootstrap
    {
        // The canonical primary members that only player actions change: layout, ownership, corridor content and
        // placed room content. A native draft is tied to this digest, so a timed save cannot make it stale.
        private static readonly string[] LayoutMembers =
        {
            "canonicalSpatialAuthority", "spatialFloors", "structuralLifecycleAndOwnership",
            PhaseFiveSaveContracts.CorridorOwnerName, FineNativeRoomContent.Owner
        };

        internal static string LayoutIdentity(byte[] document, DetachedCurrentTargetValidationContext context) =>
            LayoutIdentity(ReadRoot(document, context.Limits.Serialized, true).Fields[2].Value, context.Limits.Serialized);

        private static string LayoutIdentity(ContractJsonNode primary, SpatialSerializedInputLimits limits)
        {
            var writer = new ContractJsonWriter(limits);
            writer.Node(); writer.Token("{");
            bool first = true;
            foreach (string name in LayoutMembers)
            {
                var member = primary.Fields.Where(field => field.Key == name).Select(field => field.Value).SingleOrDefault();
                if (member == null) continue;
                if (!first) writer.Token(",");
                first = false;
                writer.String(name); writer.Token(":");
                DetachedCompleteSaveContract.WriteCanonicalNode(writer, member);
            }
            writer.Token("}");
            return SpatialContractSha256.Compute(writer.Finish());
        }

        internal sealed partial class ColdValidation
        {
            // The running dungeon of this verified head. The head itself is not changed by it.
            internal RunningDungeon Run() => replay?.Complete == true && replay.Starter != null
                ? new RunningDungeon(replay.ForkForCut(), context, id) : null;

            internal bool RestoresExactly(RunningDungeon running) => replay?.Complete == true &&
                running.Core.SameSavedState(replay.Coordinator);
        }

        internal enum PlayerActionKind { RoomContent, FloorLayout, FloorShell, FloorActivation, ManualAdmission }

        // The dungeon in memory. One thread owns an instance; a copy shares nothing that either side changes.
        internal sealed class RunningDungeon
        {
            private readonly ReplayCursor cursor;
            private readonly DetachedCurrentTargetValidationContext context;
            private readonly string id;

            internal RunningDungeon(object verifiedCursor, DetachedCurrentTargetValidationContext context, string id)
            {
                cursor = verifiedCursor as ReplayCursor ?? throw new InvalidDataException(Invalid);
                this.context = context;
                this.id = id;
            }

            internal FineDetachedForeground Core => cursor.Coordinator;
            internal long PlayedThrough => cursor.Coordinator.ProcessedThrough.Milliseconds;
            internal IReadOnlyList<FineNativeRoomContent.Placement> Placements =>
                cursor.Content?.Placements ?? Array.Empty<FineNativeRoomContent.Placement>();
            internal IReadOnlyDictionary<string, IReadOnlyList<FineCell>> Footprints => cursor.Content?.Footprints;
            internal string Layout() => LayoutIdentity(cursor.Primary(), context.Limits.Serialized);

            internal RunningDungeon Copy() => new RunningDungeon(cursor.ForkForCut(), context, id);

            // Play up to `through`. Visitors start arriving at a tick, never at a moment that depends on how the time
            // was divided: until their schedule runs, time advances one tick at a time. `validated` supplies a full
            // validation of the current state, which is needed once, when the schedule starts.
            internal int Advance(long through, Func<DetachedCompleteSaveValidationResult> validated)
            {
                int events = 0;
                do
                {
                    long accepted = Core.AcceptedThrough.Milliseconds, target = Math.Max(accepted, through);
                    bool tick = false;
                    if (!Core.HasNativeSchedule)
                    {
                        long boundary = checked((accepted / Core.NativeTickWidth + 1) * Core.NativeTickWidth);
                        if (boundary <= target) { target = boundary; tick = true; }
                    }
                    events += Core.RunTo(target);
                    if (tick) StartVisitors(validated);
                }
                while (Core.AcceptedThrough.Milliseconds < through);
                return events;
            }

            // Start automatic visitors when the dungeon has become able to attract them.
            internal void StartVisitors(Func<DetachedCompleteSaveValidationResult> validated)
            {
                if (!Core.CanSeedNativeSchedule()) return;
                if (!Core.HasNativeLayout) cursor.EnsureNativeLayout(validated(), VisitorOrigin());
                Core.SeedNativeSchedule();
            }

            // What a visit's identity is derived from besides its own facts: this save and this moment of the dungeon.
            // Never a saved document, so no identity depends on when the game happened to save.
            private string VisitorOrigin() => SpatialContractSha256.Compute(RunSimulation.RunCheckpointCodec.Bytes(writer =>
            {
                writer.Write("fine.visitor.origin.v1"); writer.Write(id);
                writer.Write(Core.ProcessedThrough.Milliseconds); writer.Write(Core.ProcessedThrough.SubMillisecond);
            }));

            // One player action at the current moment. A refusal throws a stable reason and may leave this copy
            // unusable, so the caller applies it to a copy of its own.
            internal void Apply(PlayerActionKind kind, byte[] journal, Func<DetachedCompleteSaveValidationResult> validated)
            {
                if (!Core.ProcessedThrough.Equals(Core.AcceptedThrough)) throw new InvalidDataException(TransactionalDungeonDraft.PendingReason);
                switch (kind)
                {
                    case PlayerActionKind.RoomContent: cursor.EditRoom(journal); break;
                    case PlayerActionKind.FloorLayout: cursor.BuildFloorLayout(journal); break;
                    case PlayerActionKind.FloorShell: cursor.ConstructFloorShell(); break;
                    case PlayerActionKind.FloorActivation: cursor.ActivateFloorTwo(); break;
                    case PlayerActionKind.ManualAdmission:
                        if (!Core.HasNativeLayout) cursor.EnsureNativeLayout(validated(), VisitorOrigin());
                        Core.AdmitManual(VisitorOrigin());
                        break;
                    default: throw new InvalidDataException(Invalid);
                }
            }

            internal FineNativeRoomContent.Effect PreviewRoomContent(FineRoomContentIntent intent)
            {
                if (!Core.ProcessedThrough.Equals(Core.AcceptedThrough)) throw new InvalidDataException(TransactionalDungeonDraft.PendingReason);
                return ((ReplayCursor)cursor.ForkForCut()).EditRoom(intent.Copy());
            }

            // Step 1 of a timed save (design, 3.2): encode this exact state, reload it from its bytes, require the
            // reloaded dungeon to equal this one, and run what opening the save would run, its receipt included.
            // `checkpoint` may stop the build; nothing is on disk yet.
            internal SavedDungeon BuildSave(FineAcceptedInputReceipt previous, UnixTimePoint wall,
                SaveSpatialMigrationLimitsProfile limits, Action checkpoint)
            {
                byte[] document = EncodeOccupiedRoot(cursor, context, id, checked(previous.Sequence + 1), previous.ReferenceRoot,
                    previous.Transcript, wall, out var records);
                checkpoint();
                var reloaded = new ColdValidation(document, context, records);
                while (!reloaded.Continue(64)) checkpoint();
                checkpoint();
                if (!reloaded.RestoresExactly(this)) throw new InvalidDataException(FineLiveReason.ReloadDiffers);
                checkpoint();
                var validated = DetachedCompleteSaveContract.ValidateNativeCandidate(document, context, reloaded);
                if (!validated.IsValid || validated.FinePublication == null ||
                    !DetachedCanonicalSaveSession.OpenVerifiedFineReadback(document, validated, context, limits).IsSuccess ||
                    !MvpDungeonPlacements.CanonicalMvpRouteProjection.TryPublishValidated(validated, context.Production, out _, out _))
                    throw new InvalidDataException(FineLiveReason.WouldNotOpen);
                var serialized = context.Limits.Serialized;
                // Issue refuses a receipt that does not follow the current one.
                var receipt = FineAcceptedInputReceipt.Issue(validated.FinePublication, document, previous, serialized);
                if (!receipt.Matches(document, validated.FinePublication, serialized)) throw new InvalidDataException(FineLiveReason.WouldNotOpen);
                var closure = FineRecordClosure.Compute(RootReferences(document, context), records, context.FineRootLimits.Store);
                return new SavedDungeon(document, closure.Records, receipt, validated);
            }
        }

        // One complete save, proved but not yet written.
        internal sealed class SavedDungeon
        {
            internal byte[] Document { get; }
            internal IReadOnlyList<FineStoredRecord> Records { get; }
            internal FineAcceptedInputReceipt Receipt { get; }
            internal DetachedCompleteSaveValidationResult Validated { get; }

            internal SavedDungeon(byte[] document, IReadOnlyList<FineStoredRecord> records, FineAcceptedInputReceipt receipt,
                DetachedCompleteSaveValidationResult validated)
            { Document = document; Records = records; Receipt = receipt; Validated = validated; }
        }
    }
}
