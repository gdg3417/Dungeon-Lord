#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonLayout;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.Structures;
using NUnit.Framework;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public class DetachedCanonicalSaveSessionTests
    {
        [Test]
        public void Capture_InvalidNonWorkloadLimits_ReturnsCandidateInvalid()
        {
            var profile = new SaveSpatialMigrationLimitsProfile(
                new RawSavePayloadClassificationLimits(100, 4, 4, 4, 20, 200),
                new CanonicalSpatialSerializationLimits(default(SpatialSerializedInputLimits),
                    new CanonicalSpatialSaveWorkloadLimits(10, 10)),
                new DetachedWholeSaveLimits(100, 100, 10, 100));

            DetachedRecognizedSaveStateSnapshotResult result =
                DetachedRecognizedSaveStateSnapshot.Capture(new SaveData(), profile);

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Reason,
                Is.EqualTo(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason));
            Assert.That(result.Reason,
                Is.Not.EqualTo(DetachedWholeSaveCandidateSerializer.WorkloadExceededReason));
        }

        [Test]
        public void ReopenAndReplaceTwicePreservesCompleteSaveEvidence()
        {
            Fixture fixture = CreateFixture();
            DetachedCanonicalSaveSessionResult opened = DetachedCanonicalSaveSession.Open(
                fixture.Bytes, fixture.Context, fixture.Profile);
            Assert.That(opened.IsSuccess, Is.True, opened.Reason);
            DetachedCanonicalSaveSessionResult first = opened.Session.PrepareSpatialOnlyReplacement(
                State(fixture.State.Authority, Array.Empty<SavedSpatialFloor>()), Array.Empty<StructuralInvestmentRecord>());
            Assert.That(first.IsSuccess, Is.True, first.Reason);
            AssertSpatialOnlyEvidence(first.Update.GetBytes());
            Assert.That(first.Update.State.Floors, Is.Empty);

            DetachedCanonicalSaveSessionResult reopened = DetachedCanonicalSaveSession.Open(
                first.Update.GetBytes(), fixture.Context, fixture.Profile);
            Assert.That(reopened.IsSuccess, Is.True, reopened.Reason);
            DetachedCanonicalSpatialSaveState oneRoom = WithOneRoom(fixture);
            DetachedCanonicalSaveSessionResult second = reopened.Session.PrepareSpatialOnlyReplacement(oneRoom, StructuralInvestment.Zero(oneRoom));
            Assert.That(second.IsSuccess, Is.True, second.Reason);
            AssertSpatialOnlyEvidence(second.Update.GetBytes());
            Assert.That(second.Update.State.Floors, Has.Length.EqualTo(1));
            Assert.That(reopened.Session.PrepareSpatialOnlyReplacement(oneRoom, StructuralInvestment.Zero(oneRoom)).Update.GetBytes(),
                Is.EqualTo(second.Update.GetBytes()));
            Assert.That(opened.Session.GetCurrentBytes(), Is.EqualTo(fixture.Bytes));
        }

        [Test]
        public void InvalidAndWorkloadFailureDoNotCreateAnUpdate()
        {
            Fixture fixture = CreateFixture();
            Assert.That(DetachedCanonicalSaveSession.Open(new byte[] { 1 }, fixture.Context,
                fixture.Profile).IsSuccess, Is.False);
            Assert.That(DetachedCanonicalSaveSession.Open(fixture.Bytes, null,
                fixture.Profile).IsSuccess, Is.False);
            var constrained = new SaveSpatialMigrationLimitsProfile(fixture.Profile.Raw,
                fixture.Profile.Canonical, new DetachedWholeSaveLimits(1,
                    fixture.Profile.Whole.MaximumCopiedValueBytes,
                    fixture.Profile.Whole.MaximumUnknownMembers,
                    fixture.Profile.Whole.MaximumUnknownMemberBytes));
            DetachedCanonicalSaveSessionResult opened = DetachedCanonicalSaveSession.Open(
                fixture.Bytes, fixture.Context, constrained);
            Assert.That(opened.IsSuccess, Is.True);
            DetachedCanonicalSaveSessionResult failed = opened.Session.PrepareSpatialOnlyReplacement(fixture.State);
            Assert.That(failed.IsSuccess, Is.False);
            Assert.That(failed.Reason, Is.EqualTo(DetachedWholeSaveCandidateSerializer.WorkloadExceededReason));
            Assert.That(opened.Session.GetCurrentBytes(), Is.EqualTo(fixture.Bytes));
        }

        [Test]
        public void CurrentRecognizedStateUpdatesWhileLegacySpatialEvidenceStaysFrozen()
        {
            Fixture fixture = CreateFixture();
            DetachedCanonicalSaveSession session = DetachedCanonicalSaveSession.Open(
                fixture.Bytes, fixture.Context, fixture.Profile).Session;
            SaveData firstLive = LiveState(200, 17, 31d, "research.first", "objective.first");
            firstLive.lastSavedUtcUnix = 200;
            var unprovedTime = session.PrepareLiveReplacement(
                DetachedRecognizedSaveStateSnapshot.Capture(firstLive, fixture.Profile), fixture.State);
            Assert.That(unprovedTime.IsSuccess, Is.False);
            Assert.That(unprovedTime.Reason, Is.EqualTo(RecoveryEpisode.Invalid));
            CollectionAssert.AreEqual(fixture.Bytes, session.GetCurrentBytes());
            firstLive.lastSavedUtcUnix = 1;
            MutateLegacySpatialProjection(firstLive, "placement.option.room.narrow_hall");
            DetachedRecognizedSaveStateSnapshotResult firstSnapshot =
                DetachedRecognizedSaveStateSnapshot.Capture(firstLive, fixture.Profile);

            DetachedCanonicalSaveSessionResult first = session.PrepareLiveReplacement(firstSnapshot, fixture.State);

            Assert.That(first.IsSuccess, Is.True, first.Reason);
            AssertLiveState(first.Update.GetBytes(), 200, 17, 31d, "research.first", "objective.first");
            AssertFrozenLegacy(first.Update.GetBytes());
            AssertUnknownEvidence(first.Update.GetBytes());

            DetachedCanonicalSaveSession reopened = DetachedCanonicalSaveSession.Open(
                first.Update.GetBytes(), fixture.Context, fixture.Profile).Session;
            SaveData secondLive = LiveState(300, 29, 47d, "research.second", "objective.second");
            MutateLegacySpatialProjection(secondLive, "placement.option.room.narrow_hall");
            DetachedRecognizedSaveStateSnapshotResult secondSnapshot =
                DetachedRecognizedSaveStateSnapshot.Capture(secondLive, fixture.Profile);
            DetachedCanonicalSaveSessionResult second = reopened.PrepareLiveReplacement(secondSnapshot,
                State(fixture.State.Authority, Array.Empty<SavedSpatialFloor>()), Array.Empty<StructuralInvestmentRecord>());

            Assert.That(second.IsSuccess, Is.True, second.Reason);
            AssertLiveState(second.Update.GetBytes(), 300, 29, 47d, "research.second", "objective.second");
            AssertFrozenLegacy(second.Update.GetBytes());
            AssertUnknownEvidence(second.Update.GetBytes());
            Assert.That(DetachedCanonicalSaveSession.Open(second.Update.GetBytes(), fixture.Context,
                fixture.Profile).IsSuccess, Is.True);
            Assert.That(reopened.PrepareLiveReplacement(secondSnapshot,
                State(fixture.State.Authority, Array.Empty<SavedSpatialFloor>()), Array.Empty<StructuralInvestmentRecord>()).Update.GetBytes(),
                Is.EqualTo(second.Update.GetBytes()));
        }

        [Test]
        public void AbsentLegacySpatialEvidenceRemainsAbsentDespiteInitializedRuntimeFields()
        {
            Fixture fixture = CreateFixture(false);
            DetachedCanonicalSaveSession session = DetachedCanonicalSaveSession.Open(
                fixture.Bytes, fixture.Context, fixture.Profile).Session;
            SaveData live = LiveState(400, 41, 53d, "research.absent", "objective.absent");
            DetachedCanonicalSaveSessionResult result = session.PrepareLiveReplacement(
                DetachedRecognizedSaveStateSnapshot.Capture(live, fixture.Profile), fixture.State);

            Assert.That(result.IsSuccess, Is.True, result.Reason);
            string json = Encoding.UTF8.GetString(result.Update.GetBytes());
            Assert.That(json, Does.Not.Contain("mvpDungeonPlacements"));
            Assert.That(json, Does.Not.Contain("mvpDungeonFloorLayout"));
            Assert.That(json, Does.Not.Contain("mvpRoomSlotAssignments"));
        }

        [Test]
        public void ClearedNullableRecognizedStateDoesNotRetainOrRevivePriorValue()
        {
            Fixture fixture = CreateFixture(false, false, true);
            DetachedCanonicalSaveSession session = DetachedCanonicalSaveSession.Open(
                fixture.Bytes, fixture.Context, fixture.Profile).Session;
            SaveData live = LiveState(500, 43, 59d, "research.clear", "objective.clear");
            live.researchPending = null;
            live.researchProgress = null;
            live.lastOfflineSummary = null;

            DetachedCanonicalSaveSessionResult result = session.PrepareLiveReplacement(
                DetachedRecognizedSaveStateSnapshot.Capture(live, fixture.Profile), fixture.State);

            Assert.That(result.IsSuccess, Is.True, result.Reason);
            string json = Encoding.UTF8.GetString(result.Update.GetBytes());
            Assert.That(json, Does.Not.Contain(fixture.Context.RecoveryInputs.Bootstrap.researchPendingScaffold.projectId));
            Assert.That(json, Does.Not.Contain(fixture.Context.RecoveryInputs.Bootstrap.researchProgressScaffold.ruleSourceId));
            Assert.That(json, Does.Contain("\"researchPending\":null"));
            Assert.That(json, Does.Contain("\"researchProgress\":null"));
            Assert.That(json, Does.Contain("\"lastOfflineSummary\":null"));
            DetachedCompleteSaveValidationResult validated =
                DetachedCompleteSaveContract.ParseValidateAndRoundTrip(
                    result.Update.GetBytes(), fixture.Context);
            Assert.That(validated.IsValid, Is.True, validated.Reason);
            Assert.That(CanonicalMvpRouteProjection.TryPublishValidated(validated,
                fixture.Context.Production, out SaveData published, out string publishReason),
                Is.True, publishReason);
            Assert.That(published.researchPending, Is.Null);
            Assert.That(published.researchProgress, Is.Null);
            Assert.That(published.lastOfflineSummary, Is.Null);
        }

        [Test]
        public void FrozenLegacyNullEvidenceRemainsNullDespiteRuntimeInitializers()
        {
            Fixture fixture = CreateFixture(true, true);
            DetachedCanonicalSaveSession session = DetachedCanonicalSaveSession.Open(
                fixture.Bytes, fixture.Context, fixture.Profile).Session;
            SaveData live = LiveState(600, 47, 61d, "research.null", "objective.null");

            DetachedCanonicalSaveSessionResult result = session.PrepareLiveReplacement(
                DetachedRecognizedSaveStateSnapshot.Capture(live, fixture.Profile), fixture.State);

            Assert.That(result.IsSuccess, Is.True, result.Reason);
            string json = Encoding.UTF8.GetString(result.Update.GetBytes());
            Assert.That(json, Does.Contain("\"mvpDungeonPlacements\":null"));
            Assert.That(json, Does.Contain("\"mvpDungeonFloorLayout\":null"));
            Assert.That(json, Does.Contain("\"mvpRoomSlotAssignments\":null"));
        }

        [Test]
        public void SnapshotWorkloadFailureCannotFallBackToSpatialOnlyReplacement()
        {
            Fixture fixture = CreateFixture();
            var constrainedCanonical = new CanonicalSpatialSerializationLimits(
                new SpatialSerializedInputLimits(1, 1, 0, 0, 1), fixture.Profile.Canonical.Spatial);
            var constrained = new SaveSpatialMigrationLimitsProfile(fixture.Profile.Raw,
                constrainedCanonical, fixture.Profile.Whole);
            DetachedRecognizedSaveStateSnapshotResult capture =
                DetachedRecognizedSaveStateSnapshot.Capture(LiveState(700, 53, 67d,
                    "research.fail", "objective.fail"), constrained);
            DetachedCanonicalSaveSession session = DetachedCanonicalSaveSession.Open(
                fixture.Bytes, fixture.Context, fixture.Profile).Session;

            DetachedCanonicalSaveSessionResult failed =
                session.PrepareLiveReplacement(capture, fixture.State);

            Assert.That(capture.IsSuccess, Is.False);
            Assert.That(capture.Snapshot, Is.Null);
            Assert.That(capture.Reason, Is.EqualTo(DetachedWholeSaveCandidateSerializer.WorkloadExceededReason));
            Assert.That(failed.IsSuccess, Is.False);
            Assert.That(failed.Update, Is.Null);
            Assert.That(failed.Reason, Is.EqualTo(DetachedWholeSaveCandidateSerializer.WorkloadExceededReason));
            Assert.That(session.GetCurrentBytes(), Is.EqualTo(fixture.Bytes));
        }

        private static Fixture CreateFixture(bool includeLegacy = true, bool nullLegacy = false,
            bool includeNullable = false)
        {
            SaveSpatialMigrationLimitsLoadResult loadedLimits = SaveSpatialMigrationLimitsLoader.Load(
                File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath));
            Assert.That(loadedLimits.IsSuccess, Is.True, loadedLimits.Reason);
            SaveSpatialMigrationLimitsProfile profile = loadedLimits.Profile;
            const string assignments = "\"mvpRoomSlotAssignments\":{\"Rooms\":[{" +
                "\"FloorIndex\":0,\"RoomIndex\":0,\"RoomOptionId\":\"placement.option.room.basic\"," +
                "\"MonsterOptionIds\":[],\"TrapOptionIds\":[],\"LootNodeOptionIds\":[]}],\"NextRevision\":2}";
            const string floor = "\"mvpDungeonFloorLayout\":{\"Nodes\":[{" +
                "\"FloorIndex\":0,\"NodeIndex\":0,\"SlotId\":\"slot.0\",\"CategoryId\":\"placement.category.room\"," +
                "\"OptionId\":\"placement.option.room.basic\",\"Revision\":1}],\"NextRevision\":2}";
            const string placements = "\"mvpDungeonPlacements\":{\"Entries\":[{" +
                "\"CategoryId\":\"placement.category.room\",\"OptionId\":\"placement.option.room.basic\"," +
                "\"Revision\":1}],\"NextRevision\":2}";
            string legacy = includeLegacy ? nullLegacy
                ? "\"mvpDungeonPlacements\":null,\"mvpDungeonFloorLayout\":null," +
                    "\"mvpRoomSlotAssignments\":null,"
                : placements + "," + floor + "," + assignments + "," : string.Empty;
            var bootstrap = JsonUtility.FromJson<ContentBootstrap>(Encoding.UTF8.GetString(H1F4RecoveryContractTests.Inputs()[10]));
            string project = bootstrap.researchPendingScaffold.projectId;
            string slot = bootstrap.researchPendingScaffold.slotId;
            string progressRule = bootstrap.researchProgressScaffold.ruleSourceId;
            string nullable = includeNullable
                ? "\"researchPending\":{\"SlotId\":\"" + slot + "\",\"ProjectId\":\"" + project + "\"}," +
                    "\"researchProgress\":{\"SlotId\":\"" + slot + "\",\"ProjectId\":\"" + project + "\"," +
                    "\"ProgressUnits\":0.5,\"CompletionPending\":false,\"RuleSourceIdUsed\":\"" + progressRule + "\"}," +
                    "\"lastOfflineSummary\":{\"RuleResolved\":true},"
                : string.Empty;
            Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture prepared =
                Gd66DetachedSpatialMigrationTransactionTests.PrepareStart("\"dungeonLayout\":{\"Slots\":[]}," + legacy + nullable +
                    "\"unknownPrimary\":[1,{\"n\":1.00}]",
                    "\"rootUnknown\":{\"lexical\":1.00,\"items\":[true,null,{\"s\":\"a \\\" b \\\\ c\"}]}",
                    profile.Whole, profile.Canonical);
            byte[] bytes = PhaseFourTestSupport.SyntheticCurrent(prepared.FrozenSixteen, profile.Canonical);
            var context = PhaseFourTestSupport.CurrentContext(prepared.Compatibility,
                prepared.Production, prepared.LegacyBytes, profile.Canonical);
            DetachedCompleteSaveValidationResult validated =
                DetachedCompleteSaveContract.ParseValidateAndRoundTrip(bytes, context);
            Assert.That(validated.IsValid, Is.True, validated.Reason);
            return new Fixture(bytes, context, profile, validated.State);
        }

        private static DetachedCanonicalSpatialSaveState WithOneRoom(Fixture fixture)
        {
            DetachedCanonicalMutationResult built = DetachedCanonicalSpatialMutation.Prepare(fixture.State,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId, MvpDungeonPlacementIds.BasicRoomOptionId),
                fixture.Context.Production, fixture.Context.Compatibility, fixture.Context.Configuration,
                fixture.Profile.Canonical, null, null, null, null, null, fixture.Context.RoomContentOccupancy);
            Assert.That(built.IsSuccess, Is.True, built.Reason);
            return built.State;
        }

        private static DetachedCanonicalSpatialSaveState State(CanonicalSpatialAuthorityMarker authority,
            SavedSpatialFloor[] floors) => new DetachedCanonicalSpatialSaveState
        {
            Authority = new CanonicalSpatialAuthorityMarker
            {
                CanonicalLayoutContractVersion = authority.CanonicalLayoutContractVersion,
                CreationKind = authority.CreationKind,
                MigrationTransactionId = authority.MigrationTransactionId,
                MigrationDescriptorFingerprint = authority.MigrationDescriptorFingerprint
            },
            Floors = floors,
            LifecycleAndOwnership = NativeStructuralIdentity.CreateInitialLifecycle(floors)
        };

        private static void AssertSpatialOnlyEvidence(byte[] bytes)
        {
            string json = Encoding.UTF8.GetString(bytes);
            Assert.That(json, Does.Contain("\"dungeonLayout\":{\"Slots\":[]}"));
            AssertUnknownEvidence(bytes);
        }

        private static void AssertUnknownEvidence(byte[] bytes)
        {
            string json = Encoding.UTF8.GetString(bytes);
            Assert.That(json, Does.Contain("\"unknownPrimary\":[1,{\"n\":1.00}]"));
            Assert.That(json, Does.Contain("\"rootUnknown\":{\"lexical\":1.00,\"items\":[true,null,{\"s\":\"a \\\" b \\\\ c\"}]}"));
        }

        private static SaveData LiveState(long saved, int runSequence, double mana,
            string researchId, string objectiveId) => new SaveData
        {
            saveVersion = 7,
            contentVersion = "current-content",
            createdUtcUnix = 100,
            // Ordinary detached metadata candidates retain the synthetic owner's
            // W=1. The other lifecycle fields remain independently asserted.
            lastSavedUtcUnix = 1,
            lastPausedUtcUnix = saved - 2,
            lastResumedUtcUnix = saved - 1,
            totalTicks = saved * 10,
            lastKnownAppState = "Paused",
            dungeonLayout = DungeonLayoutState.CreateEmpty(1, 1),
            structureRuntime = new StructureRuntimeState { ManaReserve = mana, Heat = 4d },
            runHistory = new RunHistoryState { NextRunSequence = runSequence },
            completedResearch = new CompletedResearchState
            {
                ProjectIds = new[] { researchId }, LastCompletedProjectId = researchId,
                LastCompletionRuleSourceId = "rule.research"
            },
            completedObjectives = new CompletedObjectiveState
            {
                ObjectiveIds = new[] { objectiveId }, LastCompletedObjectiveId = objectiveId,
                LastCompletionRuleSourceId = "rule.objective"
            },
            integrityFlags = new[] { "current" }
        };

        private static void MutateLegacySpatialProjection(SaveData save, string option)
        {
            save.mvpDungeonPlacements = new MvpDungeonPlacementState
            {
                Entries = new System.Collections.Generic.List<MvpDungeonPlacementEntry>
                { new MvpDungeonPlacementEntry(MvpDungeonPlacementIds.RoomCategoryId, option, 99) },
                NextRevision = 100
            };
            save.mvpDungeonFloorLayout = null;
            save.mvpRoomSlotAssignments = null;
        }

        private static void AssertLiveState(byte[] bytes, long saved, int runSequence, double mana,
            string researchId, string objectiveId)
        {
            SaveData save = JsonUtility.FromJson<SaveRoot>(Encoding.UTF8.GetString(bytes)).primary;
            Assert.That(save.lastSavedUtcUnix, Is.EqualTo(1));
            // The strict owner is deliberately NonSerialized for JsonUtility.
            var limits = PhaseFourTestSupport.ProductionProfile().Canonical.Serialized;
            Assert.That(ContractJson.TryParse(bytes, limits, new SpatialIssueCollector(64), out var root), Is.True);
            Assert.That(TimeProvenance.TryRead(root.Fields[2].Value, 17, out var time), Is.True);
            Assert.That(time.AccountedBoundary, Is.EqualTo(new UnixTimePoint(1, 0)));
            Assert.That(save.lastPausedUtcUnix, Is.EqualTo(saved - 2));
            Assert.That(save.lastResumedUtcUnix, Is.EqualTo(saved - 1));
            Assert.That(save.totalTicks, Is.EqualTo(saved * 10));
            Assert.That(save.runHistory.NextRunSequence, Is.EqualTo(runSequence));
            Assert.That(save.structureRuntime.ManaReserve, Is.EqualTo(mana));
            Assert.That(save.completedResearch.LastCompletedProjectId, Is.EqualTo(researchId));
            Assert.That(save.completedObjectives.LastCompletedObjectiveId, Is.EqualTo(objectiveId));
            Assert.That(save.dungeonLayout.FloorCount, Is.EqualTo(1));
            Assert.That(save.dungeonLayout.SlotsPerFloor, Is.EqualTo(1));
            Assert.That(save.dungeonLayout.Slots, Has.Count.EqualTo(1));
            Assert.That(save.dungeonLayout.Slots[0].FloorIndex, Is.EqualTo(0));
            Assert.That(save.dungeonLayout.Slots[0].SlotIndex, Is.EqualTo(0));
            Assert.That(save.dungeonLayout.Slots[0].StructureId, Is.Empty);
        }

        private static void AssertFrozenLegacy(byte[] bytes)
        {
            string json = Encoding.UTF8.GetString(bytes);
            Assert.That(json, Does.Contain("\"mvpDungeonPlacements\":{\"Entries\":[{" +
                "\"CategoryId\":\"placement.category.room\",\"OptionId\":\"placement.option.room.basic\"," +
                "\"Revision\":1}],\"NextRevision\":2}"));
            Assert.That(json, Does.Contain("\"mvpDungeonFloorLayout\":{\"Nodes\":[{"));
            Assert.That(json, Does.Contain("\"mvpRoomSlotAssignments\":{\"Rooms\":[{"));
            Assert.That(json, Does.Not.Contain("placement.option.room.narrow_hall"));
        }

        private sealed class Fixture
        {
            internal Fixture(byte[] bytes, DetachedCurrentTargetValidationContext context,
                SaveSpatialMigrationLimitsProfile profile, DetachedCanonicalSpatialSaveState state)
            { Bytes = bytes; Context = context; Profile = profile; State = state; }
            internal byte[] Bytes { get; }
            internal DetachedCurrentTargetValidationContext Context { get; }
            internal SaveSpatialMigrationLimitsProfile Profile { get; }
            internal DetachedCanonicalSpatialSaveState State { get; }
        }
    }
}
#endif
