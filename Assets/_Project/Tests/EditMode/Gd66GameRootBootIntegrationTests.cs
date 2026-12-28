#if UNITY_EDITOR
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Reflection;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using FrozenMigration = DungeonBuilder.M0.Tests.EditMode.Gd66DetachedSpatialMigrationTransactionTests;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public sealed class Gd66GameRootBootIntegrationTests
    {
        private GameObject rootObject;
        private readonly Dictionary<SaveService, BootOwner> bootOwners = new Dictionary<SaveService, BootOwner>();

        private sealed class BootClock : IPreciseTimeSource
        {
            internal long Seconds = 100;
            internal double Monotonic;
            public UnixTimePoint UtcNow() => new UnixTimePoint(Seconds, 0);
            public long UtcNowUnixSeconds() => Seconds;
            internal void Advance(int seconds) { Seconds += seconds; Monotonic += seconds; }
        }

        private sealed class BootOwner
        {
            internal RecoveryRuntimeInputs Inputs;
            internal ProductionSpatialContentSnapshot Production;
            internal BootClock Clock;
            internal TimeService Time;
            internal ISpatialMigrationFileSystem FileSystem;
        }

        [Test]
        public void MissingRecoveryBindingRefusesNativeCreationWithoutPublication()
        {
            var fixture = Fixture();
            var fs = new Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem();
            var service = UnboundService(fixture, fs, "root-unbound-native.json");
            Assert.That(service.LoadOrCreate("gd66-live", out string banner), Is.Null);
            var refused = NativeCanonicalSaveCreator.Create(service.SavePath, fs, new SaveData(),
                fixture.Compatibility, fixture.Production, fixture.LegacyBytes,
                service.CanonicalLimitsForTests, PhaseFourTestSupport.Acquisition(
                    service.StructuralEconomyForTests, fixture.Limits, 1000),
                PhaseFourTestSupport.Occupancy(fixture.Limits));
            Assert.That(refused.Reason, Is.EqualTo(RecoveryEpisode.Invalid));
            Assert.That(banner, Is.EqualTo(Gd66MigrationReasonRegistry.PlayerLocalizationKey(refused.Reason)));
            Assert.That(service.CanonicalSession, Is.Null);
            Assert.That(fs.Exists(service.SavePath), Is.False);
            TestContext.WriteLine("Unbound native first guard: " + refused.Reason + "; banner=" + banner);
        }

        [Test]
        public void UnboundCurrentLoaderRefusesExactHistoricalRepairBytes()
        {
            var fixture = NarrowHallLegacyFixture();
            byte[] candidate = PrepareFrozenNarrowHallRepair(fixture);
            var fs = new FrozenMigration.DeterministicFileSystem();
            var errors = new List<string>();
            var service = UnboundService(fixture, fs, "root-unbound-repair.json", errors);
            fs.Seed(service.SavePath, fixture.Original);

            Assert.That(PersistFrozenNarrowHallRepair(fs, service.SavePath, fixture, candidate), Is.Null);
            CollectionAssert.AreEqual(candidate, fs.ReadAllBytes(service.SavePath));
            AssertObsoleteBootLoad(service, fs, errors, candidate);
        }

        [TearDown]
        public void TearDown()
        {
            if (rootObject != null) Object.DestroyImmediate(rootObject);
            bootOwners.Clear();
        }

        [Test]
        public void SuccessfulCanonicalBootCompletionInstallsAuthorityAndEntersHome()
        {
            Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture fixture = Fixture();
            var fileSystem = new Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem();
            SaveService service = Service(fixture, fileSystem, "root-success.json");
            SaveData canonical = service.LoadOrCreate("gd66-live", out string banner);
            Assert.That(canonical, Is.Not.Null, banner);
            DetachedCanonicalSaveSession beforeSession = service.CanonicalSession;
            GameRoot root = Root(service, canonical);

            bool completed = CompleteBoot(root, canonical, true);

            Assert.That(completed, Is.True);
            Assert.That(root.Save, Is.Not.Null);
            Assert.That(root.Save.validatedCanonicalSpatialState, Is.Not.Null);
            Assert.That(root.TimeService, Is.Not.Null);
            Assert.That(root.TimeService.AttachedSaveForTests, Is.SameAs(root.Save));
            Assert.That(root.Save, Is.Not.SameAs(canonical));
            Assert.That(service.CanonicalSession, Is.Not.SameAs(beforeSession));
            Assert.That(service.CanonicalSession.GetCurrentBytes(),
                Is.EqualTo(fileSystem.ReadAllBytes(service.SavePath)));
            Assert.That(root.GameplayServicesInitializedForTests, Is.True);
            Assert.That(root.StateLine, Does.Contain("Home"));
        }

        [Test]
        public void PassiveManaUsesConfiguredPeriodicSaveAndReopensFractionalBalance()
        {
            Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture fixture = Fixture();
            var fileSystem = new Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem();
            const string fileName = "root-passive-mana-periodic.json";
            SaveService service = Service(fixture, fileSystem, fileName);
            SaveData canonical = service.LoadOrCreate("gd66-live", out string banner);
            Assert.That(canonical, Is.Not.Null, banner);
            DetachedCanonicalWriteResult starter = service.ExecuteCanonicalMutation(canonical,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));
            Assert.That(starter.IsSuccess, Is.True, starter.Reason);
            DetachedCanonicalWriteResult cleared = service.SetQaMana(starter.RuntimeProjection, false);
            Assert.That(cleared.IsSuccess, Is.True, cleared.Reason);
            GameRoot root = Root(service, cleared.RuntimeProjection);
            Assert.That(CompleteBoot(root, cleared.RuntimeProjection, true), Is.True);
            byte[] bootBytes = fileSystem.ReadAllBytes(service.SavePath);
            ContentBootstrap bootstrap = JsonUtility.FromJson<ContentBootstrap>(RequiredAsset(
                "Assets/_Project/Data/Bootstrap/content_bootstrap.json").text);

            root.TimeService.Update(bootstrap.tickSeconds);
            CollectionAssert.AreEqual(bootBytes, fileSystem.ReadAllBytes(service.SavePath));
            root.TimeService.Update(bootstrap.tickSeconds);
            CollectionAssert.AreEqual(bootBytes, fileSystem.ReadAllBytes(service.SavePath));
            root.TimeService.Update(bootstrap.tickSeconds);
            CollectionAssert.AreEqual(bootBytes, fileSystem.ReadAllBytes(service.SavePath),
                "The legacy delta-time pump cannot progress a bound canonical foreground owner");
            // Schema17 publishes accepted foreground work atomically. Three real
            // observations, rather than the inactive legacy tick pump, must own
            // the same three ticks and durable fractional balance on reopen.
            AdvanceForeground(root, service, bootstrap.tickSeconds);
            AdvanceForeground(root, service, bootstrap.tickSeconds);
            AdvanceForeground(root, service, bootstrap.tickSeconds);
            CollectionAssert.AreNotEqual(bootBytes, fileSystem.ReadAllBytes(service.SavePath));

            SaveService reopenedService = Service(fixture, fileSystem, fileName);
            SaveData reopened = reopenedService.LoadOrCreate("gd66-live", out banner);
            Assert.That(reopened, Is.Not.Null, banner);
            Assert.That(reopened.totalTicks, Is.EqualTo(3));
            Assert.That(reopened.structureRuntime.ManaReserve, Is.EqualTo(1.5d));
        }

        [TestCase(6, "north", FloorRouteConnectionKind.DirectDoorway, "Direct Doorway", "")]
        [TestCase(7, "east", FloorRouteConnectionKind.PhysicalCorridor, "Straight Stone Corridor", "(1,6)")]
        public void StructuralDeletionThroughRealRootPersistsPublishesAndPresents(int targetY,
            string terminalPoint, FloorRouteConnectionKind kind, string connectionText, string footprintText)
        {
            Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture fixture = Fixture();
            var fileSystem = new Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem();
            SaveService service = Service(fixture, fileSystem, "root-structural-deletion-" + targetY + ".json");
            SaveData empty = service.LoadOrCreate("gd66-live", out string banner);
            Assert.That(empty, Is.Not.Null, banner);
            DetachedCanonicalWriteResult starter = service.ExecuteCanonicalMutation(empty,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));
            Assert.That(starter.IsSuccess, Is.True, starter.Reason);
            StructuralEditPreview construction = service.PreviewStructuralConstruction(
                new StructuralConstructionRequest { RoomDefinitionId = "spatial.room.basic",
                    Anchor = new TileCoordinate(0, targetY), Orientation = CardinalOrientation.Zero,
                    TerminalConnectionPointId = terminalPoint });
            DetachedCanonicalWriteResult r2 = service.ExecuteCanonicalMutation(starter.RuntimeProjection,
                DetachedCanonicalMutationRequest.Construct(construction));
            Assert.That(r2.IsSuccess, Is.True, r2.Reason);
            GameRoot root = Root(service, r2.RuntimeProjection); LoadPlayerFacingContent(root);
            var overlay = rootObject.AddComponent<BootstrapOverlay>(); root.overlay = overlay; overlay.Bind(root);
            Assert.That(CompleteBoot(root, r2.RuntimeProjection, true), Is.True);
            string target = "compat.floor.00.room.player.0000";
            string completionId = root.Save.validatedCanonicalSpatialState.Floors[0].Layout.Nodes.Single(value =>
                value.Kind == FloorRouteNodeKind.Completion).NodeId;
            string terminalId = root.Save.validatedCanonicalSpatialState.Floors[0].FixedStructures.Single(value =>
                value.Kind == FixedSpatialStructureKind.CompletionTerminal).FixedStructureInstanceId;

            StructuralEditPreview preview = root.PreviewStructuralDeletion(
                new StructuralDeletionRequest { TargetRoomInstanceId = target });

            Assert.That(preview.IsValid, Is.True, string.Join(",", preview.ReasonCodes));
            Assert.That(preview.ConnectionKind, Is.EqualTo(kind));
            string presentation = overlay.BuildDeletionPreviewPresentation(preview);
            Assert.That(presentation, Does.Contain("Basic Room"));
            Assert.That(presentation, Does.Contain(connectionText));
            Assert.That(presentation, Does.Contain(preview.PreviousUsedFloorSpace.ToString()));
            Assert.That(presentation, Does.Contain(preview.ResultingUsedFloorSpace.ToString()));
            Assert.That(presentation, Does.Contain(preview.ResultingRemainingFloorSpace.ToString()));
            if (footprintText.Length != 0) Assert.That(presentation, Does.Contain(footprintText));
            if (preview.Consequences.Any(value => value.Kind == StructuralChangeKind.FixedStructureMoved &&
                    !value.From.Equals(value.To)))
                Assert.That(presentation, Does.Contain("Completion Terminal"));
            Assert.That(presentation, Does.Not.Contain(target));
            DetachedCanonicalWriteResult deletion = root.CommitStructuralDeletion();
            Assert.That(deletion.IsSuccess, Is.True, deletion.Reason);
            Assert.That(root.Save, Is.SameAs(deletion.RuntimeProjection));
            Assert.That(root.Save.validatedCanonicalSpatialState.Floors[0].Layout.Rooms.Any(value =>
                value.RoomInstanceId == target), Is.False);
            Assert.That(root.Save.validatedCanonicalSpatialState.Floors[0].Layout.Nodes.Single(value =>
                value.Kind == FloorRouteNodeKind.Completion).NodeId, Is.EqualTo(completionId));
            Assert.That(root.Save.validatedCanonicalSpatialState.Floors[0].FixedStructures.Single(value =>
                value.Kind == FixedSpatialStructureKind.CompletionTerminal).FixedStructureInstanceId,
                Is.EqualTo(terminalId));
            Assert.That(root.StructuralDeletionPreview, Is.Null);
            Assert.That(root.StructuralRenovationPreview, Is.Null);
            Assert.That(root.StructuralConstructionPreview, Is.Null);
            StructuralEditPreview reconstruction = root.PreviewStructuralConstruction(
                new StructuralConstructionRequest { RoomDefinitionId = "spatial.room.basic",
                    Anchor = new TileCoordinate(0, targetY), Orientation = CardinalOrientation.Zero,
                    TerminalConnectionPointId = terminalPoint });
            Assert.That(reconstruction.IsValid, Is.True, string.Join(",", reconstruction.ReasonCodes));
            DetachedCanonicalWriteResult rebuilt = root.CommitStructuralConstruction();
            Assert.That(rebuilt.IsSuccess, Is.True, rebuilt.Reason);
            Assert.That(root.Save, Is.SameAs(rebuilt.RuntimeProjection));
            Assert.That(root.StructuralConstructionPreview, Is.Null);
            SaveService reopenedService = Service(fixture, fileSystem, "root-structural-deletion-" + targetY + ".json");
            SaveData reopened = reopenedService.LoadOrCreate("gd66-live", out banner);
            Assert.That(reopened, Is.Not.Null, banner);
            Assert.That(reopened.validatedCanonicalSpatialState.Floors[0].Layout.Rooms.Select(value => value.RoomInstanceId),
                Does.Contain("compat.floor.00.room.player.0001").And.Not.Contain(target));
            Assert.That(reopened.validatedCanonicalSpatialState.Floors[0].Layout.Nodes.Single(value =>
                value.Kind == FloorRouteNodeKind.Completion).NodeId, Is.EqualTo(completionId));
            Assert.That(reopened.validatedCanonicalSpatialState.Floors[0].FixedStructures.Single(value =>
                value.Kind == FixedSpatialStructureKind.CompletionTerminal).FixedStructureInstanceId, Is.EqualTo(terminalId));
        }

        [Test]
        public void StructuralDeletionMissingRuntimePolicyFailsClosedThroughRealRoot()
        {
            Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture fixture = Fixture();
            var fileSystem = new Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem();
            SaveService service = Service(fixture, fileSystem, "root-deletion-policy-missing.json");
            SaveData empty = service.LoadOrCreate("gd66-live", out _);
            DetachedCanonicalWriteResult starter = service.ExecuteCanonicalMutation(empty,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));
            StructuralEditPreview construction = service.PreviewStructuralConstruction(
                new StructuralConstructionRequest { RoomDefinitionId = "spatial.room.basic",
                    Anchor = new TileCoordinate(0, 6), Orientation = CardinalOrientation.Zero,
                    TerminalConnectionPointId = "north" });
            DetachedCanonicalWriteResult r2 = service.ExecuteCanonicalMutation(starter.RuntimeProjection,
                DetachedCanonicalMutationRequest.Construct(construction));
            service.ConfigureStructuralRemovalPolicy(null);
            GameRoot root = Root(service, r2.RuntimeProjection); Assert.That(CompleteBoot(root, r2.RuntimeProjection, true), Is.True);
            SaveData before = root.Save;
            StructuralEditPreview preview = root.PreviewStructuralDeletion(new StructuralDeletionRequest
                { TargetRoomInstanceId = "compat.floor.00.room.player.0000" });
            Assert.That(preview.IsValid, Is.False);
            Assert.That(preview.ReasonCodes, Is.EqualTo(new[] { StructuralDeletionService.PolicyUnavailableReason }));
            Assert.That(root.CommitStructuralDeletion().IsSuccess, Is.False);
            Assert.That(root.Save, Is.SameAs(before));
        }

        [Test]
        public void BootstrapDeletionPresentationLocalizesReturnedRemovedAndAllBlockingContentWithoutRawIds()
        {
            Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture fixture = Fixture();
            var fileSystem = new Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem();
            SaveService service = Service(fixture, fileSystem, "bootstrap-deletion-presentation.json");
            SaveData empty = service.LoadOrCreate("gd66-live", out _);
            DetachedCanonicalWriteResult starter = service.ExecuteCanonicalMutation(empty,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));
            DetachedCanonicalWriteResult r2 = service.ExecuteCanonicalMutation(starter.RuntimeProjection,
                DetachedCanonicalMutationRequest.Construct(service.PreviewStructuralConstruction(
                    new StructuralConstructionRequest { RoomDefinitionId = "spatial.room.basic",
                        Anchor = new TileCoordinate(0, 6), Orientation = CardinalOrientation.Zero,
                        TerminalConnectionPointId = "north" })));
            const string target = "compat.floor.00.room.player.0000";
            DetachedCanonicalWriteResult monster = service.ExecuteCanonicalMutation(r2.RuntimeProjection,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.SkeletonOptionId, target));
            DetachedCanonicalWriteResult trap = service.ExecuteCanonicalMutation(monster.RuntimeProjection,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.TrapCategoryId,
                    MvpDungeonPlacementIds.SpikeTrapOptionId, target));
            GameRoot root = Root(service, trap.RuntimeProjection); LoadPlayerFacingContent(root);
            var overlay = rootObject.AddComponent<BootstrapOverlay>(); root.overlay = overlay; overlay.Bind(root);
            Assert.That(CompleteBoot(root, trap.RuntimeProjection, true), Is.True);
            StructuralEditPreview returned = root.PreviewStructuralDeletion(
                new StructuralDeletionRequest { TargetRoomInstanceId = target });
            string returnedText = overlay.BuildDeletionPreviewPresentation(returned);
            Assert.That(returnedText, Does.Contain("Skeleton")); Assert.That(returnedText, Does.Contain("Spike Trap"));
            Assert.That(returnedText, Does.Contain("returned to your custody"));
            foreach (StructuralChange consequence in returned.Consequences)
                Assert.That(returnedText, Does.Not.Contain(consequence.StableId));

            var removed = new StructuralEditPreview { Operation = StructuralEditOperation.Deletion,
                TargetRoomInstanceId = target, RoomDefinitionId = "spatial.room.basic",
                PreviousUsedFloorSpace = 42, ResultingUsedFloorSpace = 26,
                ResultingRemainingFloorSpace = 74, ConnectionKind = FloorRouteConnectionKind.DirectDoorway,
                ReasonCodes = System.Array.Empty<string>(), DetachedCandidate = returned.DetachedCandidate,
                Consequences = new[] { new StructuralChange { Kind = StructuralChangeKind.ContentRemoved,
                    StableId = "test.assignment.secret", ProposedDefinitionId = MvpDungeonPlacementIds.SkeletonOptionId } } };
            string removedText = overlay.BuildDeletionPreviewPresentation(removed);
            Assert.That(removedText, Does.Contain("removed permanently"));
            Assert.That(removedText, Does.Not.Contain("returned to your custody"));
            Assert.That(removedText, Does.Not.Contain("test.assignment.secret"));

            StructuralEditPreview blocked = StructuralDeletionService.Invalid(
                StructuralContentRemovalPolicyAuthority.MissingOrUnresolvedReason,
                new StructuralDeletionRequest { TargetRoomInstanceId = target });
            blocked.BlockingContentOptionIds = new[] { MvpDungeonPlacementIds.BasicLootNodeOptionId,
                "placement.option.loot_node.glittering_hoard",
                "placement.option.loot_node.hidden_cache" };
            string blockedText = overlay.BuildDeletionPreviewPresentation(blocked);
            Assert.That(blockedText, Does.Contain("Basic Loot Node"));
            Assert.That(blockedText, Does.Contain("Glittering Hoard"));
            Assert.That(blockedText, Does.Contain("Hidden Cache"));
            Assert.That(blockedText.IndexOf("Basic Loot Node", System.StringComparison.Ordinal), Is.LessThan(
                blockedText.IndexOf("Glittering Hoard", System.StringComparison.Ordinal)));
            Assert.That(blockedText, Does.Not.Contain(target));
        }

        [Test]
        public void StructuralConstructionThroughRealRootPersistsPublishesAndClearsPreview()
        {
            Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture fixture = Fixture();
            var fileSystem = new Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem();
            SaveService service = Service(fixture, fileSystem, "root-structural-construction.json");
            SaveData empty = service.LoadOrCreate("gd66-live", out string banner);
            Assert.That(empty, Is.Not.Null, banner);
            DetachedCanonicalWriteResult starter = service.ExecuteCanonicalMutation(empty,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));
            Assert.That(starter.IsSuccess, Is.True, starter.Reason);
            GameRoot root = Root(service, starter.RuntimeProjection);
            LoadPlayerFacingContent(root);
            var overlay = rootObject.AddComponent<BootstrapOverlay>();
            root.overlay = overlay;
            overlay.Bind(root);
            Assert.That(overlay.StructuralConstructionControlsAvailable, Is.False);
            Assert.That(overlay.SelectedStructuralRoomDefinitionId, Is.Null);
            Assert.That(CompleteBoot(root, starter.RuntimeProjection, true), Is.True);
            SaveData before = root.Save;
            Assert.That(overlay.StructuralConstructionControlsAvailable, Is.True);
            Assert.That(overlay.SelectedStructuralRoomDefinitionId, Is.EqualTo("spatial.room.basic"));
            CollectionAssert.AreEqual(new[] { CardinalOrientation.Zero },
                overlay.SelectableStructuralOrientations);
            Assert.That(overlay.SelectedStructuralOrientation, Is.EqualTo(CardinalOrientation.Zero));
            Assert.That(overlay.SelectableStructuralConnectionPointIds, Does.Contain(
                overlay.SelectedStructuralTerminalConnectionPointId));
            CollectionAssert.AreEqual(fixture.Production.Catalog.Rooms.Single(value =>
                value.RoomDefinitionId == overlay.SelectedStructuralRoomDefinitionId).ConnectionPoints
                .Select(value => value.ConnectionPointId).Where(IsOfferedByThisScreen).OrderBy(value => value, System.StringComparer.Ordinal),
                overlay.SelectableStructuralConnectionPointIds);
            Assert.That(overlay.SelectedStructuralTerminalConnectionPointId,
                Is.EqualTo(overlay.SelectableStructuralConnectionPointIds[0]));
            Assert.That(overlay.SelectedStructuralRoomDisplayName, Is.EqualTo("Basic Room"));
            Assert.That(overlay.SelectedStructuralRoomDisplayName, Does.Not.Contain("spatial.room."));
            StructuralEditPreview immediate = overlay.PreviewStructuralConstruction();
            Assert.That(immediate.ReasonCodes, Does.Not.Contain(StructuralEditService.InvalidContextReason));
            string[] productionAllowed = fixture.Production.Catalog.Floors.Single(value =>
                value.FloorDefinitionId == root.Save.validatedCanonicalSpatialState.Floors[0].FloorDefinitionId &&
                value.FloorIndex == root.Save.validatedCanonicalSpatialState.Floors[0].FloorIndex)
                .AllowedRoomDefinitionIds.OrderBy(value => value, System.StringComparer.Ordinal).ToArray();
            CollectionAssert.AreEqual(productionAllowed, overlay.SelectableStructuralRoomDefinitionIds);
            Assert.That(overlay.CycleStructuralRoom(), Is.True);
            Assert.That(overlay.SelectedStructuralRoomDefinitionId, Is.EqualTo("spatial.room.large_chamber"));
            CollectionAssert.AreEqual(new[] { CardinalOrientation.Zero, CardinalOrientation.Ninety },
                overlay.SelectableStructuralOrientations);
            Assert.That(overlay.SelectedStructuralRoomDisplayName, Is.EqualTo("Large Chamber"));
            Assert.That(overlay.SelectedStructuralRoomDisplayName, Does.Not.Contain("spatial.room."));
            CollectionAssert.AreEqual(fixture.Production.Catalog.Rooms.Single(value =>
                value.RoomDefinitionId == overlay.SelectedStructuralRoomDefinitionId).ConnectionPoints
                .Select(value => value.ConnectionPointId).Where(IsOfferedByThisScreen).OrderBy(value => value, System.StringComparer.Ordinal),
                overlay.SelectableStructuralConnectionPointIds);
            Assert.That(overlay.SelectableStructuralConnectionPointIds, Does.Contain(
                overlay.SelectedStructuralTerminalConnectionPointId));
            Assert.That(overlay.CycleStructuralRoom(), Is.True);
            Assert.That(overlay.SelectedStructuralRoomDefinitionId, Is.EqualTo("spatial.room.rectangle"));
            CollectionAssert.AreEqual(new[] { CardinalOrientation.Zero, CardinalOrientation.Ninety },
                overlay.SelectableStructuralOrientations);
            Assert.That(overlay.SelectedStructuralRoomDisplayName, Is.EqualTo("Rectangle Room"));
            Assert.That(overlay.SelectedStructuralRoomDisplayName, Does.Not.Contain("spatial.room."));
            CollectionAssert.AreEqual(fixture.Production.Catalog.Rooms.Single(value =>
                value.RoomDefinitionId == overlay.SelectedStructuralRoomDefinitionId).ConnectionPoints
                .Select(value => value.ConnectionPointId).Where(IsOfferedByThisScreen).OrderBy(value => value, System.StringComparer.Ordinal),
                overlay.SelectableStructuralConnectionPointIds);
            Assert.That(overlay.SelectedStructuralTerminalConnectionPointId,
                Is.EqualTo(overlay.SelectableStructuralConnectionPointIds[0]));
            Assert.That(overlay.CycleStructuralRoom(), Is.True);
            Assert.That(overlay.SelectedStructuralRoomDefinitionId, Is.EqualTo("spatial.room.basic"));
            for (int step = 0; step < 6; step++) overlay.AdjustStructuralAnchor(0, 1);
            while (overlay.SelectedStructuralTerminalConnectionPointId != "north")
                Assert.That(overlay.CycleStructuralConnectionPoint(), Is.True);
            Assert.That(overlay.PreviewStructuralConstruction().IsValid, Is.True);
            Assert.That(overlay.StructuralFeedback, Is.Not.Empty);
            Assert.That(overlay.StructuralAnchorDisplay, Is.EqualTo("Anchor: (0, 6)"));
            Assert.That(overlay.StructuralConnectionPointDisplay, Does.Contain("North"));
            overlay.AdjustStructuralAnchor(1, 0);
            Assert.That(overlay.StructuralAnchorDisplay, Is.EqualTo("Anchor: (1, 6)"));
            Assert.That(root.StructuralConstructionPreview, Is.Null);
            overlay.AdjustStructuralAnchor(-1, 0);
            Assert.That(overlay.StructuralAnchorDisplay, Is.EqualTo("Anchor: (0, 6)"));
            Assert.That(root.PreviewStructuralConstruction(new StructuralConstructionRequest {
                RoomDefinitionId = "spatial.room.basic", Anchor = new TileCoordinate(0, 6),
                Orientation = CardinalOrientation.Zero, TerminalConnectionPointId = "north" }).IsValid, Is.True);
            overlay.AdjustStructuralAnchor(-1, 0);
            Assert.That(overlay.SelectedStructuralAnchor.X, Is.EqualTo(-1));
            Assert.That(overlay.StructuralAnchorDisplay, Is.EqualTo("Anchor: (-1, 6)"));
            Assert.That(root.StructuralConstructionPreview, Is.Null);
            overlay.AdjustStructuralAnchor(1, 0);
            Assert.That(root.PreviewStructuralConstruction(new StructuralConstructionRequest {
                RoomDefinitionId = "spatial.room.basic", Anchor = new TileCoordinate(0, 6),
                Orientation = CardinalOrientation.Zero, TerminalConnectionPointId = "north" }).IsValid, Is.True);
            overlay.AdjustStructuralAnchor(0, 1);
            Assert.That(overlay.StructuralAnchorDisplay, Is.EqualTo("Anchor: (0, 7)"));
            Assert.That(root.StructuralConstructionPreview, Is.Null);
            overlay.AdjustStructuralAnchor(0, -1);
            Assert.That(root.PreviewStructuralConstruction(new StructuralConstructionRequest {
                RoomDefinitionId = "spatial.room.basic", Anchor = new TileCoordinate(0, 6),
                Orientation = CardinalOrientation.Zero, TerminalConnectionPointId = "north" }).IsValid, Is.True);
            overlay.AdjustStructuralAnchor(0, -1);
            Assert.That(overlay.StructuralAnchorDisplay, Is.EqualTo("Anchor: (0, 5)"));
            Assert.That(root.StructuralConstructionPreview, Is.Null);
            overlay.AdjustStructuralAnchor(0, 1);
            // The basic room has a second exit on its north side.
            Assert.That(overlay.CycleStructuralConnectionPoint(), Is.True);
            Assert.That(overlay.SelectedStructuralTerminalConnectionPointId, Is.EqualTo("north.2"));
            Assert.That(overlay.StructuralConnectionPointDisplay, Does.Contain("North"));
            Assert.That(overlay.CycleStructuralConnectionPoint(), Is.True);
            Assert.That(overlay.StructuralConnectionPointDisplay, Does.Contain("South"));
            Assert.That(overlay.CycleStructuralRoom(), Is.True);
            Assert.That(overlay.StructuralConnectionPointDisplay, Does.Contain("East"));
            Assert.That(overlay.CycleStructuralOrientation(), Is.True);
            Assert.That(overlay.StructuralConnectionPointDisplay, Does.Contain("South"));
            Assert.That(overlay.CycleStructuralRoom(), Is.True);
            Assert.That(overlay.CycleStructuralRoom(), Is.True);
            while (overlay.SelectedStructuralTerminalConnectionPointId != "north")
                Assert.That(overlay.CycleStructuralConnectionPoint(), Is.True);
            Assert.That(overlay.PreviewStructuralConstruction().IsValid, Is.True);
            DetachedCanonicalWriteResult intervening = service.ExecuteCanonicalMutation(root.Save,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.SkeletonOptionId));
            Assert.That(intervening.IsSuccess, Is.True, intervening.Reason);
            Assert.That(root.StructuralConstructionPreview, Is.Null);
            Assert.That(overlay.StructuralFeedback, Is.Empty);
            overlay.AdjustStructuralAnchor(1, 0);
            Assert.That(root.StructuralConstructionPreview, Is.Null);
            overlay.AdjustStructuralAnchor(-1, 0);
            var validRequest = new StructuralConstructionRequest { RoomDefinitionId = "spatial.room.basic",
                Anchor = new TileCoordinate(0, 6), Orientation = CardinalOrientation.Zero,
                TerminalConnectionPointId = "north" };
            Assert.That(root.PreviewStructuralConstruction(validRequest).IsValid, Is.True);
            Assert.That(overlay.CycleStructuralRoom(), Is.True);
            Assert.That(root.StructuralConstructionPreview, Is.Null);
            Assert.That(overlay.CommitStructuralConstruction(), Is.Null);
            Assert.That(root.PreviewStructuralConstruction(validRequest).IsValid, Is.True);
            Assert.That(overlay.CycleStructuralOrientation(), Is.True);
            Assert.That(root.StructuralConstructionPreview, Is.Null);
            Assert.That(overlay.CommitStructuralConstruction(), Is.Null);
            Assert.That(root.PreviewStructuralConstruction(validRequest).IsValid, Is.True);
            overlay.AdjustStructuralAnchor(1, 0);
            Assert.That(root.StructuralConstructionPreview, Is.Null);
            Assert.That(overlay.CommitStructuralConstruction(), Is.Null);
            overlay.AdjustStructuralAnchor(-1, 0);
            Assert.That(root.PreviewStructuralConstruction(validRequest).IsValid, Is.True);
            Assert.That(overlay.CycleStructuralConnectionPoint(), Is.True);
            Assert.That(root.StructuralConstructionPreview, Is.Null);
            Assert.That(overlay.CommitStructuralConstruction(), Is.Null);
            TileCoordinate terminalBefore = before.validatedCanonicalSpatialState.Floors[0]
                .FixedStructures.Single(value => value.Kind == FixedSpatialStructureKind.CompletionTerminal).Anchor;
            StructuralEditPreview invalid = root.PreviewStructuralConstruction(
                new StructuralConstructionRequest { RoomDefinitionId = "spatial.room.basic",
                    Anchor = new TileCoordinate(-100, -100), Orientation = CardinalOrientation.Zero,
                    TerminalConnectionPointId = "north" });
            Assert.That(invalid.IsValid, Is.False);
            Assert.That(invalid.ReasonCodes, Does.Contain(StructuralEditService.OutOfBoundsReason));
            Assert.That(overlay.BuildStructuralPreviewPresentation(invalid), Does.Contain(
                root.Content.GetString(StructuralEditService.OutOfBoundsReason, string.Empty)));

            StructuralEditPreview corridorPreview = root.PreviewStructuralConstruction(
                new StructuralConstructionRequest { RoomDefinitionId = "spatial.room.basic",
                    Anchor = new TileCoordinate(5, 2), Orientation = CardinalOrientation.Zero,
                    TerminalConnectionPointId = "east" });
            Assert.That(corridorPreview.IsValid, Is.True, string.Join(",", corridorPreview.ReasonCodes));
            Assert.That(corridorPreview.ConnectionKind, Is.EqualTo(FloorRouteConnectionKind.PhysicalCorridor));
            CollectionAssert.AreEqual(new[] { new TileCoordinate(4, 3) },
                corridorPreview.IncomingConnectionTiles);
            Assert.That(corridorPreview.ResultingUsedFloorSpace, Is.EqualTo(43));
            Assert.That(corridorPreview.ResultingRemainingFloorSpace, Is.EqualTo(17));
            Assert.That(overlay.BuildStructuralPreviewPresentation(corridorPreview),
                Does.Contain(root.Content.GetString("ui.structural.connection.corridor", string.Empty)));

            StructuralEditPreview preview = root.PreviewStructuralConstruction(
                new StructuralConstructionRequest { RoomDefinitionId = "spatial.room.basic",
                    Anchor = new TileCoordinate(0, 6), Orientation = CardinalOrientation.Zero,
                    TerminalConnectionPointId = "north" });
            Assert.That(preview.IsValid, Is.True, string.Join(",", preview.ReasonCodes));
            Assert.That(preview.ConnectionKind, Is.EqualTo(FloorRouteConnectionKind.DirectDoorway));
            Assert.That(preview.ResultingUsedFloorSpace, Is.EqualTo(42));
            Assert.That(preview.ResultingRemainingFloorSpace, Is.EqualTo(18));
            string presentation = overlay.BuildStructuralPreviewPresentation(preview);
            Assert.That(presentation, Does.Contain(root.Content.GetString(
                "ui.structural.connection.direct", string.Empty)));
            Assert.That(presentation, Does.Contain(root.Content.GetString(
                "ui.structural.consequence.terminal_moved", string.Empty)));
            DetachedCanonicalWriteResult committed = root.CommitStructuralConstruction();

            Assert.That(committed.IsSuccess, Is.True, committed.Reason);
            Assert.That(root.Save, Is.Not.SameAs(before));
            Assert.That(root.StructuralConstructionPreview, Is.Null);
            SavedSpatialFloor floor = root.Save.validatedCanonicalSpatialState.Floors[0];
            Assert.That(floor.Layout.Rooms, Has.Length.EqualTo(2));
            Assert.That(floor.FixedStructures.Single(value =>
                value.Kind == FixedSpatialStructureKind.CompletionTerminal).Anchor, Is.Not.EqualTo(terminalBefore));
            Assert.That(service.CanonicalSession.GetCurrentBytes(),
                Is.EqualTo(fileSystem.ReadAllBytes(service.SavePath)));
        }

        [Test]
        public void StructuralMovementThroughRealRootPersistsPublishesAndReopens()
        {
            RenovationHarness harness = Renovation("root-renovation-move.json", "spatial.room.basic",
                new TileCoordinate(4, 2));
            string roomId = "compat.floor.00.room.player.0000";
            DetachedCanonicalWriteResult content = harness.Service.ExecuteCanonicalMutation(harness.Root.Save,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.SkeletonOptionId, roomId));
            Assert.That(content.IsSuccess, Is.True, content.Reason);
            SavedSpatialFloor before = harness.Root.Save.validatedCanonicalSpatialState.Floors[0];
            string nodeId = before.Layout.Nodes.Single(value => value.RoomInstanceId == roomId).NodeId;
            string[] edgeIds = before.Layout.Edges.Select(value => value.EdgeId).OrderBy(value => value).ToArray();
            string terminalId = before.FixedStructures.Single(value =>
                value.Kind == FixedSpatialStructureKind.CompletionTerminal).FixedStructureInstanceId;
            RoomContentAssignment assignment = before.RoomContents.Assignments.Single();
            string frozenLegacy = CaptureLegacySpatialEvidence(harness.Root.Save);
            DetachedCanonicalSaveSession beforeSession = harness.Service.CanonicalSession;
            StructuralEditPreview preview = harness.Root.PreviewStructuralMovement(
                new StructuralMovementRequest { RoomInstanceId = roomId, Anchor = new TileCoordinate(5, 2) });
            Assert.That(preview.IsValid, Is.True, string.Join(",", preview.ReasonCodes));

            DetachedCanonicalWriteResult committed = harness.Root.CommitStructuralRenovation();

            Assert.That(committed.IsSuccess, Is.True, committed.Reason);
            Assert.That(harness.Root.Save, Is.SameAs(committed.RuntimeProjection));
            Assert.That(harness.Root.StructuralRenovationPreview, Is.Null);
            Assert.That(harness.Service.CanonicalSession, Is.Not.SameAs(beforeSession));
            CollectionAssert.AreEqual(harness.Service.CanonicalSession.GetCurrentBytes(),
                harness.FileSystem.ReadAllBytes(harness.Service.SavePath));
            SavedSpatialFloor after = harness.Root.Save.validatedCanonicalSpatialState.Floors[0];
            Assert.That(after.Layout.Rooms.Single(value => value.RoomInstanceId == roomId).Anchor,
                Is.EqualTo(new TileCoordinate(5, 2)));
            Assert.That(after.Layout.Nodes.Single(value => value.RoomInstanceId == roomId).NodeId, Is.EqualTo(nodeId));
            CollectionAssert.AreEqual(edgeIds, after.Layout.Edges.Select(value => value.EdgeId).OrderBy(value => value));
            Assert.That(after.FixedStructures.Single(value =>
                value.Kind == FixedSpatialStructureKind.CompletionTerminal).FixedStructureInstanceId,
                Is.EqualTo(terminalId));
            AssertAssignment(assignment, after.RoomContents.Assignments.Single());
            Assert.That(CaptureLegacySpatialEvidence(harness.Root.Save), Is.EqualTo(frozenLegacy));
            SaveService reopenedService = Service(harness.Fixture, harness.FileSystem,
                "root-renovation-move.json");
            SaveData reopened = reopenedService.LoadOrCreate("gd66-live", out string banner);
            Assert.That(reopened, Is.Not.Null, banner);
            Assert.That(reopened.validatedCanonicalSpatialState.Floors[0].Layout.Rooms.Single(value =>
                value.RoomInstanceId == roomId).Anchor, Is.EqualTo(new TileCoordinate(5, 2)));
            AssertAssignment(assignment, reopened.validatedCanonicalSpatialState.Floors[0]
                .RoomContents.Assignments.Single());
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StructuralReplacementThroughRealRootPersistsPublishesAndReopens(bool replaceUpstreamBasic)
        {
            RenovationHarness harness = Renovation("root-renovation-replace.json",
                "spatial.room.large_chamber", new TileCoordinate(4, 1));
            string roomId = replaceUpstreamBasic ? harness.Root.Save.validatedCanonicalSpatialState.Floors[0].Layout.Rooms
                .Single(value => value.RoomDefinitionId == "spatial.room.basic").RoomInstanceId : "compat.floor.00.room.player.0000";
            DetachedCanonicalWriteResult content = harness.Service.ExecuteCanonicalMutation(harness.Root.Save,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.SkeletonOptionId, roomId));
            Assert.That(content.IsSuccess, Is.True, content.Reason);
            SavedSpatialFloor before = harness.Root.Save.validatedCanonicalSpatialState.Floors[0];
            string nodeId = before.Layout.Nodes.Single(value => value.RoomInstanceId == roomId).NodeId;
            string[] edgeIds = before.Layout.Edges.Select(value => value.EdgeId).OrderBy(value => value).ToArray();
            string terminalId = before.FixedStructures.Single(value =>
                value.Kind == FixedSpatialStructureKind.CompletionTerminal).FixedStructureInstanceId;
            RoomContentAssignment assignment = before.RoomContents.Assignments.Single();
            string frozenLegacy = CaptureLegacySpatialEvidence(harness.Root.Save);
            DetachedCanonicalSaveSession beforeSession = harness.Service.CanonicalSession;
            StructuralEditPreview preview = harness.Root.PreviewStructuralReplacement(
                new StructuralReplacementRequest { RoomInstanceId = roomId,
                    RoomDefinitionId = "spatial.room.rectangle" });
            Assert.That(preview.IsValid, Is.True, string.Join(",", preview.ReasonCodes));

            DetachedCanonicalWriteResult committed = harness.Root.CommitStructuralRenovation();

            Assert.That(committed.IsSuccess, Is.True, committed.Reason);
            Assert.That(harness.Root.Save, Is.SameAs(committed.RuntimeProjection));
            Assert.That(harness.Root.StructuralRenovationPreview, Is.Null);
            Assert.That(harness.Service.CanonicalSession, Is.Not.SameAs(beforeSession));
            CollectionAssert.AreEqual(harness.Service.CanonicalSession.GetCurrentBytes(),
                harness.FileSystem.ReadAllBytes(harness.Service.SavePath));
            SavedSpatialFloor after = harness.Root.Save.validatedCanonicalSpatialState.Floors[0];
            Assert.That(after.Layout.Rooms.Single(value => value.RoomInstanceId == roomId).RoomDefinitionId,
                Is.EqualTo("spatial.room.rectangle"));
            Assert.That(after.Layout.Nodes.Single(value => value.RoomInstanceId == roomId).NodeId, Is.EqualTo(nodeId));
            CollectionAssert.AreEqual(edgeIds, after.Layout.Edges.Select(value => value.EdgeId).OrderBy(value => value));
            Assert.That(after.FixedStructures.Single(value =>
                value.Kind == FixedSpatialStructureKind.CompletionTerminal).FixedStructureInstanceId,
                Is.EqualTo(terminalId));
            AssertAssignment(assignment, after.RoomContents.Assignments.Single());
            Assert.That(CaptureLegacySpatialEvidence(harness.Root.Save), Is.EqualTo(frozenLegacy));
            SaveService reopenedService = Service(harness.Fixture, harness.FileSystem,
                "root-renovation-replace.json");
            SaveData reopened = reopenedService.LoadOrCreate("gd66-live", out string banner);
            Assert.That(reopened, Is.Not.Null, banner);
            Assert.That(reopened.validatedCanonicalSpatialState.Floors[0].Layout.Rooms.Single(value =>
                value.RoomInstanceId == roomId).RoomDefinitionId, Is.EqualTo("spatial.room.rectangle"));
            AssertAssignment(assignment, reopened.validatedCanonicalSpatialState.Floors[0]
                .RoomContents.Assignments.Single());
        }

        [Test]
        public void StructuralRenovationPersistenceFailureDoesNotPublishOrReplaceSession()
        {
            RenovationHarness harness = Renovation("root-renovation-failure.json", "spatial.room.basic",
                new TileCoordinate(4, 2));
            string roomId = "compat.floor.00.room.player.0000";
            StructuralEditPreview preview = harness.Root.PreviewStructuralMovement(
                new StructuralMovementRequest { RoomInstanceId = roomId, Anchor = new TileCoordinate(5, 2) });
            Assert.That(preview.IsValid, Is.True, string.Join(",", preview.ReasonCodes));
            SaveData beforeRuntime = harness.Root.Save;
            DetachedCanonicalSaveSession beforeSession = harness.Service.CanonicalSession;
            byte[] beforeBytes = harness.FileSystem.ReadAllBytes(harness.Service.SavePath);
            harness.FileSystem.EnableTargetedFailure(
                Gd66DetachedSpatialMigrationTransactionTests.OperationType.Write, paths => true, 1, false);

            DetachedCanonicalWriteResult result = harness.Root.CommitStructuralRenovation();

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(harness.Root.Save, Is.SameAs(beforeRuntime));
            Assert.That(harness.Service.CanonicalSession, Is.SameAs(beforeSession));
            CollectionAssert.AreEqual(beforeBytes, harness.FileSystem.ReadAllBytes(harness.Service.SavePath));
            Assert.That(harness.Root.Save.validatedCanonicalSpatialState.Floors[0].Layout.Rooms.Single(value =>
                value.RoomInstanceId == roomId).Anchor, Is.EqualTo(new TileCoordinate(4, 2)));
        }

        [Test]
        public void CanonicalInterveningWritePublishesClearsFeedbackAndRejectsRetainedRenovation()
        {
            RenovationHarness harness = Renovation("root-renovation-stale.json", "spatial.room.basic",
                new TileCoordinate(4, 2));
            string roomId = "compat.floor.00.room.player.0000";
            StructuralEditPreview retained = harness.Root.PreviewStructuralMovement(
                new StructuralMovementRequest { RoomInstanceId = roomId, Anchor = new TileCoordinate(5, 2) });
            Assert.That(retained.IsValid, Is.True, string.Join(",", retained.ReasonCodes));
            Assert.That(harness.Overlay.BuildRenovationPreviewPresentation(retained), Is.Not.Empty);
            DetachedCanonicalWriteResult intervening = harness.Service.ExecuteCanonicalMutation(harness.Root.Save,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.SkeletonOptionId, roomId));
            Assert.That(intervening.IsSuccess, Is.True, intervening.Reason);
            Assert.That(harness.Root.Save, Is.SameAs(intervening.RuntimeProjection));
            Assert.That(harness.Root.StructuralRenovationPreview, Is.Null);
            Assert.That(harness.Overlay.StructuralFeedback, Is.Empty);
            DetachedCanonicalWriteResult stale = harness.Service.ExecuteCanonicalMutation(harness.Root.Save,
                DetachedCanonicalMutationRequest.Move(retained));
            Assert.That(stale.IsSuccess, Is.False);
            Assert.That(stale.Reason, Is.EqualTo(StructuralEditService.StalePreviewReason));
        }

        [Test]
        public void BootstrapRenovationPresentationDisclosesLocalizedMovementReplacementAndCapacityConsequences()
        {
            string roomId = "compat.floor.00.room.player.0000";
            RenovationHarness direct = Renovation("root-renovation-presentation-direct.json",
                "spatial.room.basic", new TileCoordinate(4, 2));
            StructuralEditPreview toCorridor = direct.Root.PreviewStructuralMovement(
                new StructuralMovementRequest { RoomInstanceId = roomId, Anchor = new TileCoordinate(5, 2) });
            string corridorText = direct.Overlay.BuildRenovationPreviewPresentation(toCorridor);
            Assert.That(corridorText, Does.Contain("Move Room 2: (4,2) -> (5,2)"));
            Assert.That(corridorText, Does.Contain("Direct Doorway -> Straight Stone Corridor"));
            Assert.That(corridorText, Does.Contain("Straight Stone Corridor: 1 (4,3)"));
            Assert.That(corridorText, Does.Contain("Completion Terminal"));
            Assert.That(corridorText, Does.Contain("Floor space used: 42 -> 43; remaining: 17"));
            Assert.That(corridorText, Does.Not.Contain("spatial.room."));
            Assert.That(corridorText, Does.Not.Contain("spatial.corridor."));

            Object.DestroyImmediate(rootObject); rootObject = null;
            RenovationHarness physical = Renovation("root-renovation-presentation-physical.json",
                "spatial.room.basic", new TileCoordinate(5, 2));
            StructuralEditPreview toDirect = physical.Root.PreviewStructuralMovement(
                new StructuralMovementRequest { RoomInstanceId = roomId, Anchor = new TileCoordinate(4, 2) });
            string directText = physical.Overlay.BuildRenovationPreviewPresentation(toDirect);
            Assert.That(directText, Does.Contain("Straight Stone Corridor -> Direct Doorway"));

            Object.DestroyImmediate(rootObject); rootObject = null;
            RenovationHarness replacement = Renovation("root-renovation-presentation-replace.json",
                "spatial.room.large_chamber", new TileCoordinate(4, 1));
            StructuralEditPreview replace = replacement.Root.PreviewStructuralReplacement(
                new StructuralReplacementRequest { RoomInstanceId = roomId,
                    RoomDefinitionId = "spatial.room.rectangle" });
            string replacementText = replacement.Overlay.BuildRenovationPreviewPresentation(replace);
            Assert.That(replacementText, Does.Contain("Replace Room 2: Large Chamber -> Rectangle Room"));
            Assert.That(replacementText, Does.Contain("Incoming connection"));
            Assert.That(replacementText, Does.Contain("Outgoing connection"));
            Assert.That(replacementText, Does.Not.Contain("spatial.room."));

            StructuralEditPreview invalid = replacement.Root.PreviewStructuralMovement(
                new StructuralMovementRequest { RoomInstanceId = roomId, Anchor = new TileCoordinate(-100, -100) });
            Assert.That(replacement.Overlay.BuildRenovationPreviewPresentation(invalid), Does.Contain(
                replacement.Root.Content.GetString(StructuralEditService.OutOfBoundsReason, string.Empty)));
        }

        [Test]
        public void BootstrapRenovationPresentationDisclosesDownstreamRoomAndTerminalMovement()
        {
            RenovationHarness harness = Renovation("root-renovation-presentation-downstream.json",
                "spatial.room.basic", new TileCoordinate(5, 2));
            SavedSpatialFloor floor = harness.Root.Save.validatedCanonicalSpatialState.Floors[0];
            string firstRoomId = floor.Layout.Nodes.Single(value => value.Kind == FloorRouteNodeKind.Room &&
                value.RoomInstanceId != "compat.floor.00.room.player.0000").RoomInstanceId;
            RoomSpatialInstance first = floor.Layout.Rooms.Single(value => value.RoomInstanceId == firstRoomId);
            StructuralEditPreview preview = harness.Root.PreviewStructuralMovement(
                new StructuralMovementRequest { RoomInstanceId = firstRoomId,
                    Anchor = new TileCoordinate(first.Anchor.X, first.Anchor.Y + 1) });
            Assert.That(preview.IsValid, Is.True, string.Join(",", preview.ReasonCodes));
            string text = harness.Overlay.BuildRenovationPreviewPresentation(preview);
            Assert.That(text, Does.Contain("Downstream rooms moved: 2"));
            Assert.That(text, Does.Contain("Completion Terminal moves"));
        }

        [Test]
        public void BootstrapSameDefinitionReplacementShowsLocalizedReasonAndCannotCommit()
        {
            RenovationHarness harness = Renovation("root-renovation-same-definition.json",
                "spatial.room.basic", new TileCoordinate(4, 2));

            StructuralEditPreview preview = harness.Overlay.PreviewStructuralReplacement();

            Assert.That(preview.IsValid, Is.False);
            Assert.That(preview.DetachedCandidate, Is.Null);
            Assert.That(preview.ReasonCodes, Is.EqualTo(new[]
                { StructuralEditService.ReplacementSameDefinitionReason }));
            string localizedReason = harness.Root.Content.GetString(
                StructuralEditService.ReplacementSameDefinitionReason, string.Empty);
            Assert.That(harness.Overlay.StructuralFeedback, Is.EqualTo(localizedReason));
            Assert.That(harness.Overlay.StructuralFeedback, Does.Not.Contain("spatial.room."));
            Assert.That(harness.Root.StructuralRenovationPreview, Is.SameAs(preview));
            Assert.That(harness.Overlay.CommitStructuralRenovation(), Is.Null);
        }

        [Test]
        public void FailedBootCompletionLeavesGameplayAndHomeUninitialized()
        {
            GameRoot root = Root(null);

            bool completed = CompleteBoot(root, null, true);

            Assert.That(completed, Is.False);
            Assert.That(root.Save, Is.Null);
            Assert.That(root.TimeService, Is.Null);
            Assert.That(root.GameplayServicesInitializedForTests, Is.False);
            Assert.That(root.StateLine, Does.Not.Contain("Home"));
        }

        [Test]
        public void ExplicitDevDeleteQuiescesCanonicalRuntimeAndFreshRootCreatesNativeSave()
        {
            Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture fixture = Fixture();
            var fileSystem = new Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem();
            var errors = new List<string>();
            const string filename = "root-delete-success.json";
            SaveService service = Service(fixture, fileSystem, filename, errors);
            SaveData canonical = service.LoadOrCreate("gd66-live", out string loadBanner);
            Assert.That(canonical, Is.Not.Null, loadBanner);
            GameRoot root = Root(service, canonical);
            Assert.That(CompleteBoot(root, canonical, true), Is.True);
            SaveData deletedRuntime = root.Save;
            long ticksBeforeDelete = deletedRuntime.totalTicks;

            bool deleted = root.TryDeleteSaveFromDevPanel(out string deleteBanner);

            Assert.That(deleted, Is.True, deleteBanner);
            Assert.That(deleteBanner, Is.EqualTo("Save deleted."));
            Assert.That(root.BannerMessage, Does.Contain("Save deleted."));
            Assert.That(service.CanonicalSession, Is.Null);
            Assert.That(fileSystem.Exists(service.SavePath), Is.False);
            Assert.That(SaveService.HasOwnedRecoveryEvidence(service.SavePath, fileSystem, 64), Is.False);
            Assert.That(root.Save, Is.Null);
            Assert.That(root.TimeService, Is.Null);
            Assert.That(root.GameplayServicesInitializedForTests, Is.False);
            Assert.That(root.ExplicitSaveDeleteQuiescedForTests, Is.True);
            var overlay = rootObject.AddComponent<BootstrapOverlay>();
            overlay.Bind(root);
            Assert.That(overlay.NormalGameplayActionsAvailable, Is.False);
            Assert.That(overlay.NarrowHallRepairOnlyVisible, Is.False);
            Assert.That(overlay.BuildCurrentPlayerFacingSmokeText(), Does.Contain("Save deleted."));
            Assert.That(overlay.BuildCurrentPlayerFacingSmokeText(), Does.Not.Contain("gd66."));
            int errorsAfterDelete = errors.Count;
            root.ApplyPauseState(true);
            root.ApplyPauseState(false);
            root.ApplyApplicationQuit();
            Assert.That(errors, Has.Count.EqualTo(errorsAfterDelete));
            Assert.That(fileSystem.Exists(service.SavePath), Is.False);
            Assert.That(deletedRuntime.totalTicks, Is.EqualTo(ticksBeforeDelete));

            Object.DestroyImmediate(rootObject);
            rootObject = null;
            SaveService restartedService = Service(fixture, fileSystem, filename, errors);
            SaveData fresh = restartedService.LoadOrCreate("gd66-live", out string restartBanner);
            Assert.That(fresh, Is.Not.Null, restartBanner);
            Assert.That(fresh.validatedCanonicalSpatialState, Is.Not.Null);
            GameRoot restartedRoot = Root(restartedService, fresh);
            Assert.That(CompleteBoot(restartedRoot, fresh, true), Is.True);
            Assert.That(restartedRoot.Save, Is.Not.Null);
            Assert.That(restartedRoot.TimeService.AttachedSaveForTests,
                Is.SameAs(restartedRoot.Save));
            Assert.That(restartedRoot.GameplayServicesInitializedForTests, Is.True);
            Assert.That(restartedRoot.StateLine, Does.Contain("Home"));
            var restartedOverlay = rootObject.AddComponent<BootstrapOverlay>();
            restartedOverlay.Bind(restartedRoot);
            Assert.That(restartedOverlay.NormalGameplayActionsAvailable, Is.True);
        }

        [Test]
        public void FailedExplicitDevDeleteStillQuiescesAndBlocksLifecycleWrites()
        {
            Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture fixture = Fixture();
            var fileSystem = new Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem();
            var errors = new List<string>();
            SaveService service = Service(fixture, fileSystem, "root-delete-failed.json", errors);
            SaveData canonical = service.LoadOrCreate("gd66-live", out string loadBanner);
            Assert.That(canonical, Is.Not.Null, loadBanner);
            GameRoot root = Root(service, canonical);
            Assert.That(CompleteBoot(root, canonical, true), Is.True);
            fileSystem.EnableFailure(
                Gd66DetachedSpatialMigrationTransactionTests.OperationType.Delete, 1);

            bool deleted = root.TryDeleteSaveFromDevPanel(out string deleteBanner);

            Assert.That(deleted, Is.False);
            Assert.That(deleteBanner, Is.EqualTo("Failed to delete save."));
            Assert.That(root.BannerMessage, Does.Contain("Failed to delete save."));
            Assert.That(root.Save, Is.Null);
            Assert.That(root.TimeService, Is.Null);
            Assert.That(root.GameplayServicesInitializedForTests, Is.False);
            Assert.That(root.ExplicitSaveDeleteQuiescedForTests, Is.True);
            int errorsAfterDelete = errors.Count;
            Assert.That(errorsAfterDelete, Is.GreaterThan(0));
            root.ApplyPauseState(true);
            root.ApplyPauseState(false);
            root.ApplyApplicationQuit();
            Assert.That(errors, Has.Count.EqualTo(errorsAfterDelete));
        }

        [Test]
        public void FrozenNarrowHallRepairMigratesOnceAndCurrentRootRemainsBlocked()
        {
            var fixture = NarrowHallLegacyFixture();
            var fileSystem = new FrozenMigration.DeterministicFileSystem();
            var errors = new List<string>();
            SaveService service = Service(fixture, fileSystem, "root-repair.json", errors);
            fileSystem.Seed(service.SavePath, fixture.Original);
            string refusal = AssertObsoleteBootLoad(service, fileSystem, errors, fixture.Original);
            AssertBlockedRootCannotRepair(service, fileSystem, fixture.Original, refusal);

            byte[] candidate = PrepareFrozenNarrowHallRepair(fixture);
            var historical = new FrozenMigration.DeterministicFileSystem();
            string path = FrozenMigration.ActivePath("frozen-root-repair");
            historical.Seed(path, fixture.Original);
            Assert.That(PersistFrozenNarrowHallRepair(historical, path, fixture, candidate), Is.Null);
            CollectionAssert.AreEqual(candidate, historical.ReadAllBytes(path));

            var repaired = Fixture(candidate);
            Assert.That(repaired.Result.IsSuccess, Is.True, repaired.Result.Reason);
            var recovery = FrozenMigration.Recovery(repaired);
            var migrated = new DetachedSpatialMigrationTransaction(historical, recovery).Execute(path, repaired.Result.Attempt);
            Assert.That(migrated.IsSuccess, Is.True, migrated.Reason);
            Assert.That(migrated.Stage, Is.EqualTo(SpatialMigrationJournalStage.Finalized));
            byte[] canonical = historical.ReadAllBytes(path);
            var frozen = DetachedCompleteSaveContract.ParseValidateFrozenSchemaSevenAndRoundTrip(canonical, repaired.Limits);
            Assert.That(frozen.IsValid, Is.True, frozen.Reason);
            Assert.That(frozen.CurrentTargetValidated, Is.False);
            Assert.That(frozen.State.Floors.Single().Layout.Rooms.Single().RoomDefinitionId, Is.EqualTo("spatial.room.basic"));
            CollectionAssert.AreEqual(repaired.Result.Attempt.Candidate.GetBytes(), frozen.GetBytes());
            var reopened = new DetachedSpatialMigrationTransaction(historical, recovery).Recover(path);
            Assert.That(reopened.IsSuccess, Is.True, reopened.Reason);
            Assert.That(reopened.TrustedPayload, Is.EqualTo(SpatialTrustedPayload.Candidate));
            CollectionAssert.AreEqual(canonical, historical.ReadAllBytes(path));
        }

        [Test]
        public void NativeReopenDefersHomeUntilCanonicalRecoveryCloses()
        {
            var fixture = Fixture();
            var fs = new FrozenMigration.DeterministicFileSystem();
            const string fileName = "root-native-recovery-barrier.json";
            var initial = Service(fixture, fs, fileName);
            Assert.That(initial.LoadOrCreate("gd66-live", out string createdBanner), Is.Not.Null, createdBanner);
            byte[] original = fs.ReadAllBytes(initial.SavePath);
            var service = Service(fixture, fs, fileName);
            var loaded = service.LoadOrCreate("gd66-live", out string banner);
            Assert.That(loaded, Is.Not.Null, banner);
            CollectionAssert.AreEqual(original, service.CanonicalSession.GetCurrentBytes());
            GameRoot root = Root(service);
            TimeService observationOwner = root.TimeService;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var completeLoad = typeof(GameRoot).GetMethod("CompleteLoadedBoot", flags);
            var update = typeof(GameRoot).GetMethod("UpdateForeground", flags);

            Assert.That(completeLoad.Invoke(root, new object[] { loaded, banner }), Is.False);
            Assert.That(root.TimeService.RecoveryClockActive, Is.True);
            Assert.That(root.StateLine, Does.Not.Contain("Home"));
            Assert.That(root.GameplayServicesInitializedForTests, Is.False);
            update.Invoke(root, null);
            Assert.That(root.Save.timeProvenance.Episode, Is.Not.Null);
            Assert.That(root.GameplayServicesInitializedForTests, Is.False);
            CollectionAssert.AreEqual(service.CanonicalSession.GetCurrentBytes(), fs.ReadAllBytes(service.SavePath));
            ObserveForegroundReturn(root);
            Assert.That(root.StateLine, Does.Contain("Home"));
            Assert.That(root.GameplayServicesInitializedForTests, Is.True);
            Assert.That(root.TimeService, Is.SameAs(observationOwner));
            Assert.That(root.TimeService.AttachedSaveForTests, Is.SameAs(root.Save));
            SaveData initialized = root.Save;
            byte[] completed = fs.ReadAllBytes(service.SavePath);
            typeof(GameRoot).GetMethod("FinishRecoveryBoot", flags).Invoke(root, null);
            Assert.That(root.Save, Is.SameAs(initialized));
            Assert.That(root.TimeService.AttachedSaveForTests, Is.SameAs(initialized));
            CollectionAssert.AreEqual(completed, fs.ReadAllBytes(service.SavePath));
        }

        [Test]
        public void FailedFrozenNarrowHallRepairPreservesBytesAndCurrentRootStaysBlocked()
        {
            var fixture = NarrowHallLegacyFixture();
            byte[] candidate = PrepareFrozenNarrowHallRepair(fixture);
            var fileSystem = new FrozenMigration.DeterministicFileSystem();
            var errors = new List<string>();
            SaveService service = Service(fixture, fileSystem, "root-repair-failed.json", errors);
            fileSystem.Seed(service.SavePath, fixture.Original);
            fileSystem.EnableFailure(FrozenMigration.OperationType.Write, 1);

            string failure = PersistFrozenNarrowHallRepair(fileSystem, service.SavePath, fixture, candidate);

            Assert.That(failure, Is.EqualTo(DetachedCanonicalWriteAuthority.AtomicSaveFailedReason));
            Assert.That(fileSystem.Operations.Any(operation => operation.Type == FrozenMigration.OperationType.Write &&
                operation.Index == 1 && !operation.MutationCompleted), Is.True);
            fileSystem.DisableFailure();
            CollectionAssert.AreEqual(fixture.Original, fileSystem.ReadAllBytes(service.SavePath));
            string refusal = AssertObsoleteBootLoad(service, fileSystem, errors, fixture.Original);
            AssertBlockedRootCannotRepair(service, fileSystem, fixture.Original, refusal);
        }

        [Test]
        public void CanonicalActionFeedbackNamesEachPlacementWithoutWritingLegacyEvidence()
        {
            Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture fixture = Fixture();
            var fileSystem = new Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem();
            SaveService service = Service(fixture, fileSystem, "root-placement-feedback.json");
            SaveData canonical = service.LoadOrCreate("gd66-live", out string loadBanner);
            Assert.That(canonical, Is.Not.Null, loadBanner);
            GameRoot root = Root(service, canonical);
            LoadPlayerFacingContent(root);
            Assert.That(CompleteBoot(root, canonical, true), Is.True);
            string frozenLegacyEvidence = CaptureLegacySpatialEvidence(root.Save);
            var overlay = rootObject.AddComponent<BootstrapOverlay>();
            overlay.Bind(root);

            PlaceAndAssertFeedback(overlay, root,
                MvpDungeonPlacementIds.RoomCategoryId, MvpDungeonPlacementIds.BasicRoomOptionId,
                "Room", "Basic Room", frozenLegacyEvidence);
            PlaceAndAssertFeedback(overlay, root,
                MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.SkeletonOptionId,
                "Monster", "Skeleton", frozenLegacyEvidence);
            root.AdjustSelectedRoomLocalContentPosition(1, 0);
            PlaceAndAssertFeedback(overlay, root,
                MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.ChillingSigilOptionId,
                "Trap", "Chilling Sigil", frozenLegacyEvidence);
            root.AdjustSelectedRoomLocalContentPosition(1, 0);
            PlaceAndAssertFeedback(overlay, root,
                MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.GlitteringHoardOptionId,
                "Loot node", "Glittering Hoard", frozenLegacyEvidence);

            CanonicalMvpRouteProjectionResult route = CanonicalMvpRouteProjection.InspectWithProductionContent(
                root.Save, root.ProductionSpatialContent);
            Assert.That(route.AuthorityState, Is.EqualTo(CanonicalMvpRuntimeAuthorityState.ValidatedCanonical));
            Assert.That(route.Rooms, Has.Length.EqualTo(1));
            Assert.That(route.Rooms[0].RoomOptionId, Is.EqualTo(MvpDungeonPlacementIds.BasicRoomOptionId));
            CollectionAssert.Contains(route.Rooms[0].AssignedMonsterOptionIds,
                MvpDungeonPlacementIds.SkeletonOptionId);
            CollectionAssert.Contains(route.Rooms[0].AssignedTrapOptionIds,
                MvpDungeonPlacementIds.ChillingSigilOptionId);
            CollectionAssert.Contains(route.Rooms[0].AssignedLootNodeOptionIds,
                MvpDungeonPlacementIds.GlitteringHoardOptionId);
        }

        [Test]
        public void CanonicalAdditiveFeedbackDoesNotClaimReplacementAndFailureDoesNotInventSuccess()
        {
            Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture fixture = Fixture();
            var fileSystem = new Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem();
            const string filename = "root-additive-feedback.json";
            SaveService service = Service(fixture, fileSystem, filename);
            SaveData canonical = service.LoadOrCreate("gd66-live", out string loadBanner);
            Assert.That(canonical, Is.Not.Null, loadBanner);
            GameRoot root = Root(service, canonical);
            LoadPlayerFacingContent(root);
            Assert.That(CompleteBoot(root, canonical, true), Is.True);
            string frozenLegacyEvidence = CaptureLegacySpatialEvidence(root.Save);
            var overlay = rootObject.AddComponent<BootstrapOverlay>();
            overlay.Bind(root);

            PlaceAndAssertFeedback(overlay, root,
                MvpDungeonPlacementIds.RoomCategoryId, MvpDungeonPlacementIds.BasicRoomOptionId,
                "Room", "Basic Room", frozenLegacyEvidence);
            PlaceAndAssertFeedback(overlay, root,
                MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.SkeletonOptionId,
                "Monster", "Skeleton", frozenLegacyEvidence);
            root.AdjustSelectedRoomLocalContentPosition(1, 0);
            PlaceAndAssertFeedback(overlay, root,
                MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId,
                "Monster", "Goblin", frozenLegacyEvidence);
            Assert.That(overlay.MvpStructurePlacementFeedback, Does.Contain("Empty slot"));
            Assert.That(overlay.MvpStructurePlacementFeedback, Does.Not.Contain("Skeleton"));

            SaveService reopenedService = Service(fixture, fileSystem, filename);
            SaveData reopened = reopenedService.LoadOrCreate("gd66-live", out string reopenBanner);
            Assert.That(reopened, Is.Not.Null, reopenBanner);
            CanonicalMvpRouteProjectionResult reopenedRoute =
                CanonicalMvpRouteProjection.InspectWithProductionContent(reopened, fixture.Production);
            CollectionAssert.AreEqual(new[]
            {
                MvpDungeonPlacementIds.SkeletonOptionId,
                MvpDungeonPlacementIds.GoblinOptionId
            }, reopenedRoute.Rooms[0].AssignedMonsterOptionIds);
            RoomContentAssignment[] reopenedMonsters = reopened.validatedCanonicalSpatialState.Floors[0]
                .RoomContents.Assignments.Where(value =>
                    value.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId).ToArray();
            CollectionAssert.AreEqual(new long[] { 0, 1 },
                reopenedMonsters.Select(value => value.Sequence).ToArray());
            Assert.That(reopenedMonsters.Select(value => value.AssignmentId).Distinct().Count(), Is.EqualTo(2));
            Assert.That(CaptureLegacySpatialEvidence(reopened), Is.EqualTo(frozenLegacyEvidence));

            Assert.That(overlay.SelectMvpPlacementCategory(MvpDungeonPlacementIds.MonsterCategoryId), Is.True);
            Assert.That(overlay.SelectMvpPlacementOption(MvpDungeonPlacementIds.SkeletonOptionId), Is.True);
            overlay.PlaceSelectedMvpStructure();

            Assert.That(overlay.MvpStructurePlacementFeedback, Is.Empty);
            Assert.That(root.BannerMessage,
                Is.EqualTo(root.Content.GetString("ui.banner.place_room_capacity_full", "ui.banner.place_room_capacity_full")));
            Assert.That(root.BannerMessage, Does.Not.Contain("gd66."));
            Assert.That(root.BannerMessage, Does.Not.Contain("Unknown category"));
            Assert.That(CaptureLegacySpatialEvidence(root.Save), Is.EqualTo(frozenLegacyEvidence));
            CanonicalMvpRouteProjectionResult route = CanonicalMvpRouteProjection.InspectWithProductionContent(
                root.Save, root.ProductionSpatialContent);
            CollectionAssert.AreEquivalent(new[]
            {
                MvpDungeonPlacementIds.SkeletonOptionId,
                MvpDungeonPlacementIds.GoblinOptionId
            }, route.Rooms[0].AssignedMonsterOptionIds);

            root.AdjustSelectedRoomLocalContentPosition(1, 0);
            PlaceAndAssertFeedback(overlay, root,
                MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId,
                "Trap", "Spike Trap", frozenLegacyEvidence);
            root.AdjustSelectedRoomLocalContentPosition(1, 0);
            PlaceAndAssertFeedback(overlay, root,
                MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SnareTrapOptionId,
                "Trap", "Snare Trap", frozenLegacyEvidence);
            byte[] beforeCapacityFailure = service.CanonicalSession.GetCurrentBytes();
            Assert.That(overlay.SelectMvpPlacementCategory(MvpDungeonPlacementIds.TrapCategoryId), Is.True);
            Assert.That(overlay.SelectMvpPlacementOption(MvpDungeonPlacementIds.ChillingSigilOptionId), Is.True);
            overlay.PlaceSelectedMvpStructure();
            Assert.That(overlay.MvpStructurePlacementFeedback, Is.Empty);
            Assert.That(root.BannerMessage, Is.EqualTo(root.Content.GetString(
                "ui.banner.place_room_capacity_full", "ui.banner.place_room_capacity_full")));
            Assert.That(root.BannerMessage, Does.Not.Contain("gd66."));
            Assert.That(root.BannerMessage, Does.Not.Contain("save.migration."));
            Assert.That(root.BannerMessage, Does.Not.Contain("placement."));
            Assert.That(root.BannerMessage, Does.Not.Contain("ui."));
            Assert.That(root.BannerMessage,
                Does.Not.Contain("saved room contains more content").IgnoreCase);
            Assert.That(service.CanonicalSession.GetCurrentBytes(), Is.EqualTo(beforeCapacityFailure));
            route = CanonicalMvpRouteProjection.InspectWithProductionContent(
                root.Save, root.ProductionSpatialContent);
            Assert.That(route.Rooms[0].Capacity.TrapCapacity, Is.EqualTo(2));
            Assert.That(route.Rooms[0].AssignedTrapOptionIds, Has.Length.EqualTo(2));
            CollectionAssert.AreEqual(new[]
            {
                MvpDungeonPlacementIds.SpikeTrapOptionId,
                MvpDungeonPlacementIds.SnareTrapOptionId
            }, route.Rooms[0].AssignedTrapOptionIds);
            Assert.That(CaptureLegacySpatialEvidence(root.Save), Is.EqualTo(frozenLegacyEvidence));
        }

        private static void PlaceAndAssertFeedback(BootstrapOverlay overlay, GameRoot root,
            string categoryId, string optionId, string categoryLabel, string optionLabel,
            string frozenLegacyEvidence)
        {
            Assert.That(overlay.SelectMvpPlacementCategory(categoryId), Is.True);
            Assert.That(overlay.SelectMvpPlacementOption(optionId), Is.True);
            overlay.PlaceSelectedMvpStructure();

            string feedback = overlay.MvpStructurePlacementFeedback;
            Assert.That(feedback, Does.Contain(categoryLabel));
            Assert.That(feedback, Does.Contain(optionLabel));
            Assert.That(feedback, Does.Not.Contain("Unknown category"));
            Assert.That(feedback, Does.Not.Contain("Unknown placement"));
            Assert.That(feedback, Does.Not.Contain("Role unavailable"));
            Assert.That(feedback, Does.Not.Contain("placement."));
            Assert.That(feedback, Does.Not.Contain("ui."));
            Assert.That(CaptureLegacySpatialEvidence(root.Save), Is.EqualTo(frozenLegacyEvidence));
        }

        private static string CaptureLegacySpatialEvidence(SaveData save)
        {
            return string.Join("|", new[]
            {
                save.mvpDungeonPlacements == null ? "null" : JsonUtility.ToJson(save.mvpDungeonPlacements),
                save.mvpDungeonFloorLayout == null ? "null" : JsonUtility.ToJson(save.mvpDungeonFloorLayout),
                save.mvpRoomSlotAssignments == null ? "null" : JsonUtility.ToJson(save.mvpRoomSlotAssignments)
            });
        }

        private static void LoadPlayerFacingContent(GameRoot root)
        {
            const string bootstrapRoot = "Assets/_Project/Data/Bootstrap/";
            TextAsset contentBootstrap = RequiredAsset(bootstrapRoot + "content_bootstrap.json");
            TextAsset buildConfig = RequiredAsset(bootstrapRoot + "build_config.json");
            TextAsset schemaVersions = RequiredAsset(bootstrapRoot + "schema_versions.json");
            TextAsset contentManifest = RequiredAsset(bootstrapRoot + "content_manifest.json");
            TextAsset devCommands = RequiredAsset(bootstrapRoot + "dev_commands.json");
            TextAsset strings = RequiredAsset(bootstrapRoot + "string_table_en.json");
            TextAsset heatRuntime = RequiredAsset(bootstrapRoot + "heat_runtime.json");
            root.Content.LoadAll(contentBootstrap, buildConfig, schemaVersions, contentManifest,
                devCommands, strings, heatRuntime, root.Logger, out string warningBanner);
            Assert.That(warningBanner, Is.Empty);
            const string spatialRoot = "Assets/_Project/Data/Production/DungeonSpatial/";
            ProductionSpatialContentLoadResult loaded = root.Content.LoadProductionSpatialContent(
                RequiredAsset(spatialRoot + "content_manifest.json"),
                RequiredAsset(spatialRoot + "dungeon_spatial_content.json"),
                new[] { RequiredAsset(spatialRoot + "string_table_en.json") },
                RequiredAsset(spatialRoot + "validation_limits.json"));
            Assert.That(loaded.Success, Is.True);
        }

        private RenovationHarness Renovation(string filename, string definitionId, TileCoordinate anchor)
        {
            Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture fixture = Fixture();
            var fileSystem = new Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem();
            SaveService service = Service(fixture, fileSystem, filename);
            SaveData empty = service.LoadOrCreate("gd66-live", out string banner);
            Assert.That(empty, Is.Not.Null, banner);
            Assert.That(empty.structureRuntime.ManaReserve, Is.EqualTo(1000),
                "The configured acquisition fixture funds native creation before canonical ownership");
            DetachedCanonicalWriteResult starter = service.ExecuteCanonicalMutation(empty,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));
            Assert.That(starter.IsSuccess, Is.True, starter.Reason);
            GameRoot root = Root(service, starter.RuntimeProjection);
            LoadPlayerFacingContent(root);
            var overlay = rootObject.AddComponent<BootstrapOverlay>();
            root.overlay = overlay;
            overlay.Bind(root);
            Assert.That(CompleteBoot(root, starter.RuntimeProjection, true), Is.True);
            StructuralEditPreview construction = root.PreviewStructuralConstruction(
                new StructuralConstructionRequest { RoomDefinitionId = definitionId, Anchor = anchor,
                    Orientation = CardinalOrientation.Zero, TerminalConnectionPointId = "north" });
            Assert.That(construction.IsValid, Is.True, string.Join(",", construction.ReasonCodes));
            DetachedCanonicalWriteResult constructed = root.CommitStructuralConstruction();
            Assert.That(constructed.IsSuccess, Is.True, constructed.Reason);
            return new RenovationHarness(fixture, fileSystem, service, root, overlay);
        }

        // Openings along the edge of a room need the route editor. This older screen offers only the inferred ones.
        private static bool IsOfferedByThisScreen(string pointId) =>
            !pointId.StartsWith("perimeter.", System.StringComparison.Ordinal);

        private static void AssertAssignment(RoomContentAssignment expected, RoomContentAssignment actual)
        {
            Assert.That(actual.AssignmentId, Is.EqualTo(expected.AssignmentId));
            Assert.That(actual.RoomInstanceId, Is.EqualTo(expected.RoomInstanceId));
            Assert.That(actual.CategoryId, Is.EqualTo(expected.CategoryId));
            Assert.That(actual.OptionId, Is.EqualTo(expected.OptionId));
            Assert.That(actual.Sequence, Is.EqualTo(expected.Sequence));
        }

        private sealed class RenovationHarness
        {
            internal RenovationHarness(Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture fixture,
                Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem fileSystem,
                SaveService service, GameRoot root, BootstrapOverlay overlay)
            { Fixture = fixture; FileSystem = fileSystem; Service = service; Root = root; Overlay = overlay; }
            internal Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture Fixture { get; }
            internal Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem FileSystem { get; }
            internal SaveService Service { get; }
            internal GameRoot Root { get; }
            internal BootstrapOverlay Overlay { get; }
        }

        private static TextAsset RequiredAsset(string path)
        {
            TextAsset asset = Asset(path);
            Assert.That(asset, Is.Not.Null, "Required test fixture asset is missing: " + path);
            return asset;
        }

        private GameRoot Root(SaveService service, SaveData loaded = null)
        {
            rootObject = new GameObject("GD66 GameRoot integration");
            GameRoot root = rootObject.AddComponent<GameRoot>();
            root.structureSimulationConfigJson = Asset("Assets/_Project/Data/Bootstrap/structure_simulation_config.json");
            root.runSimulationConfigJson = Asset("Assets/_Project/Data/Bootstrap/run_simulation_config.json");
            root.lootConfigJson = Asset("Assets/_Project/Data/Bootstrap/loot_config.json");
            root.AttachSaveServiceForTests(service);
            if (service != null)
            {
                BootOwner owner = bootOwners[service];
                // The real service consumed this bundle and clock before LoadOrCreate.
                // Attach that exact owner to the synthetic root before boot, never
                // replace a running service or rebind its canonical context.
                root.Content.BindRecoveryBootstrap(owner.Inputs);
                typeof(ContentService).GetProperty("ProductionSpatialContent").SetValue(root.Content,
                    owner.Production);
                typeof(GameRoot).GetProperty("TimeService").SetValue(root, owner.Time);
                typeof(GameRoot).GetField("recoveryRuntimeInputs", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(root, owner.Inputs);
                if (loaded != null)
                {
                    owner.Time.BindLoadedForegroundHorizon(loaded.livingDungeon.Scheduler?.AcceptedThrough ?? -1);
                    owner.Time.AttachSave(loaded);
                }
                ContentBootstrap bootstrap = owner.Inputs.Bootstrap;
                Assert.That(root.ConfigureCanonicalPassiveManaForTests(
                    owner.Inputs.Passive, owner.Inputs.Economy,
                    service.CanonicalLimitsForTests.Canonical.Spatial,
                    bootstrap.tickSeconds,
                    bootstrap.timeRules.activeSaveIntervalSeconds), Is.True);
            }
            return root;
        }

        private SaveService Service(
            Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture fixture,
            ISpatialMigrationFileSystem fileSystem, string filename, ICollection<string> errors = null)
        {
            var limits = ProductionSpatialContentWorkloadLimitParser.Parse(RequiredAsset(
                "Assets/_Project/Data/Production/DungeonSpatial/validation_limits.json")).Limits;
            var inputs = new RecoveryRuntimeInputs(H1F4RecoveryContractTests.Inputs(), fixture.Production,
                limits, fixture.Limits);
            var service = UnboundService(fixture, fileSystem, filename, errors, inputs);
            var clock = new BootClock();
            var time = new TimeService(new SimpleLogger(false), inputs.Bootstrap.tickSeconds,
                inputs.Bootstrap.timeRules.detectClockSkewSeconds, clock, () => clock.Monotonic);
            time.BeginRecoveryForeground(inputs.TwoFloor.UnitsPerSecond);
            service.SetTimeSourceForTests(clock);
            service.ConfigureRecovery(inputs, time);
            bootOwners.Add(service, new BootOwner { Inputs = inputs, Production = fixture.Production, Clock = clock, Time = time, FileSystem = fileSystem });
            return service;
        }

        private void AdvanceForeground(GameRoot root, SaveService service, int seconds)
        {
            bootOwners[service].Clock.Advance(seconds);
            typeof(GameRoot).GetMethod("UpdateForeground", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(root, null);
            Assert.That(root.TimeService, Is.SameAs(bootOwners[service].Time));
            Assert.That(typeof(GameRoot).GetField("foregroundFailure", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(root), Is.Null);
        }

        private bool CompleteBoot(GameRoot root, SaveData loaded, bool enterHome)
        {
            bool completed = root.CompleteSuccessfulBootForTests(loaded, enterHome);
            if (completed) ObserveForegroundReturn(root);
            return completed;
        }

        private void ObserveForegroundReturn(GameRoot root)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            long ticks = root.Save.totalTicks;
            double mana = root.Save.structureRuntime.ManaReserve;
            UnixTimePoint accounted = root.Save.timeProvenance.AccountedBoundary;
            TestContext.WriteLine("Boot foreground return: focused=" + Application.isFocused +
                "; paused=" + root.TimeService.IsPaused + "; deferred=" + root.TimeService.HasDeferredRecovery +
                "; episode=" + (root.Save.timeProvenance.Episode != null));
            for (int i = 0; i < 8; i++)
            {
                // Recovery boot completion can install the real foreground
                // lifecycle during this pump. Batch Editor focus remains false;
                // deliver the observed test return to that newly enabled path.
                typeof(GameRoot).GetMethod("OnApplicationFocus", flags).Invoke(root, new object[] { true });
                typeof(GameRoot).GetMethod("UpdateForeground", flags).Invoke(root, null);
                if (!root.TimeService.IsPaused && !root.TimeService.HasDeferredRecovery &&
                    !root.TimeService.RecoveryClockActive && root.Save.timeProvenance.Episode == null &&
                    root.Save.livingDungeon.IsClosed) break;
            }
            Assert.That(root.TimeService, Is.SameAs(bootOwners[root.SaveService].Time));
            Assert.That(root.TimeService.IsPaused, Is.False);
            Assert.That(root.TimeService.HasDeferredRecovery, Is.False);
            Assert.That(root.TimeService.RecoveryClockActive, Is.False);
            Assert.That(root.Save.timeProvenance.Episode, Is.Null);
            Assert.That(root.Save.livingDungeon.IsClosed, Is.True);
            Assert.That(typeof(GameRoot).GetField("foregroundFailure", flags).GetValue(root), Is.Null);
            Assert.That(root.Save.totalTicks, Is.EqualTo(ticks));
            Assert.That(root.Save.structureRuntime.ManaReserve, Is.EqualTo(mana));
            Assert.That(root.Save.timeProvenance.AccountedBoundary.Seconds, Is.EqualTo(accounted.Seconds));
            Assert.That(root.Save.timeProvenance.AccountedBoundary.Fraction100ns, Is.EqualTo(accounted.Fraction100ns));
            CollectionAssert.AreEqual(root.SaveService.CanonicalSession.GetCurrentBytes(),
                bootOwners[root.SaveService].FileSystem.ReadAllBytes(root.SaveService.SavePath));
        }

        private static SaveService UnboundService(
            Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture fixture,
            ISpatialMigrationFileSystem fileSystem, string filename, ICollection<string> errors = null,
            RecoveryRuntimeInputs inputs = null)
        {
            var logger = errors == null ? new SimpleLogger(false) :
                new SimpleLogger(false, (level, formatted) =>
                {
                    if (level == "ERROR") errors.Add(formatted);
                });
            var service = new SaveService(logger,
                new SaveConfig { fileName = filename, useAtomicWrites = true },
                Path.GetFullPath(Path.Combine(Path.GetTempPath(), "gd66-root-tests")));
            service.ConfigureCanonical(new SaveSpatialMigrationLimitsProfile(
                    Gd66DetachedSpatialMigrationTransactionTests.RawLimitsForCoordinator,
                    fixture.Limits, fixture.WholeLimits), fixture.Production, inputs?.Compatibility ?? fixture.Compatibility,
                inputs?.Configuration ?? LegacyGameplayConfigurationContract.Parse(fixture.LegacyBytes),
                inputs == null ? fixture.LegacyBytes : LegacyGameplayConfigurationContract.SerializeCanonical(inputs.Configuration),
                PhaseFourTestSupport.PositionProfiles(fixture.Limits),
                inputs?.Occupancy ?? PhaseFourTestSupport.Occupancy(fixture.Limits));
            Assert.That(StructuralContentRemovalPolicyAuthority.TryParse(RequiredAsset(
                StructuralContentRemovalPolicyAuthority.ProductionPath).bytes, out var removalPolicy), Is.True);
            service.ConfigureStructuralRemovalPolicy(removalPolicy);
            var economy = inputs?.Economy ?? PhaseFourTestSupport.Economy(fixture.Production, fixture.Limits);
            service.ConfigureStructuralEconomy(economy);
            service.ConfigureContentAcquisitionEconomy(PhaseFourTestSupport.Acquisition(
                economy, fixture.Limits, 1000)); // Test-funded structural regression fixture.
            service.SetPreflightEvaluatorForTests(path => new SpatialMigrationActivationPreflight(true,
                SpatialMigrationCapabilityReason.Ready, SpatialMigrationPlatform.WindowsEditor,
                fileSystem, Path.GetFullPath(path)));
            return service;
        }

        private static FrozenMigration.PreparedFixture NarrowHallLegacyFixture() => Fixture(Encoding.UTF8.GetBytes(
            "{\"schema\":\"save_root\",\"schemaVersion\":6,\"primary\":{\"lastSavedUtcUnix\":100," +
            "\"researchPending\":null,\"researchProgress\":null,\"mvpDungeonPlacements\":{\"Entries\":[{" +
            "\"CategoryId\":\"placement.category.room\",\"OptionId\":\"placement.option.room.narrow_hall\"," +
            "\"Revision\":1}],\"NextRevision\":2}}}"));

        private static byte[] PrepareFrozenNarrowHallRepair(FrozenMigration.PreparedFixture fixture)
        {
            Assert.That(fixture.Result.IsSuccess, Is.False);
            Assert.That(fixture.Result.Reason, Is.EqualTo(DetachedSpatialMigrationPreparer.NarrowHallReason));
            CollectionAssert.AreEqual(new[] { 0 }, LegacyNarrowHallRepair.FindRepairTargets(fixture.Classification));
            var repair = LegacyNarrowHallRepair.Prepare(fixture.Original, fixture.Classification,
                PhaseFourTestSupport.ProductionProfile().Raw, new RawSaveEnvelopeVersionContract(1, 6),
                FrozenMigration.BlankFloorForCoordinator, 0);
            Assert.That(repair.IsSuccess, Is.True, repair.Reason);
            return repair.GetBytes();
        }

        private static string PersistFrozenNarrowHallRepair(FrozenMigration.DeterministicFileSystem fs,
            string path, FrozenMigration.PreparedFixture fixture, byte[] candidate) =>
            ExactCompleteSaveAtomicPersistence.Persist(path, fs, fixture.Original, candidate,
                fixture.Limits.Serialized.MaximumCollectionRecords);

        private static string AssertObsoleteBootLoad(SaveService service, FrozenMigration.DeterministicFileSystem fs,
            List<string> errors, byte[] original)
        {
            int operationCount = fs.Operations.Count();
            Assert.That(service.LoadOrCreate("gd66-live", out string banner), Is.Null);
            CollectionAssert.AreEqual(new[] { "[ERROR] GD66 load failed: " + RecoveryEpisode.ObsoleteDevelopmentSave }, errors);
            Assert.That(banner, Is.EqualTo(RecoveryEpisode.PlayerLocalizationKey(RecoveryEpisode.ObsoleteDevelopmentSave)));
            Assert.That(service.CanonicalSession, Is.Null);
            Assert.That(service.NarrowHallRepairAvailable, Is.False);
            CollectionAssert.AreEqual(original, fs.ReadAllBytes(service.SavePath));
            Assert.That(fs.Operations.Skip(operationCount).Any(operation => operation.MutationCompleted), Is.False);
            return banner;
        }

        private void AssertBlockedRootCannotRepair(SaveService service, FrozenMigration.DeterministicFileSystem fs,
            byte[] original, string refusal)
        {
            GameRoot root = Root(service);
            root.SetBanner(refusal);
            int operationCount = fs.Operations.Count();
            Assert.That(root.TryRepairMigrationBlockedNarrowHall(), Is.False);
            Assert.That(fs.Operations.Count(), Is.EqualTo(operationCount));
            Assert.That(root.Save, Is.Null);
            Assert.That(root.TimeService, Is.SameAs(bootOwners[service].Time));
            Assert.That(root.TimeService.AttachedSaveForTests, Is.Null);
            Assert.That(root.GameplayServicesInitializedForTests, Is.False);
            Assert.That(root.StateLine, Does.Not.Contain("Home"));
            Assert.That(root.BannerMessage, Is.EqualTo(refusal));
            CollectionAssert.AreEqual(original, fs.ReadAllBytes(service.SavePath));
        }

        private static Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture Fixture(byte[] original = null)
        {
            var workload = PhaseFourTestSupport.ProductionProfile();
            return Gd66DetachedSpatialMigrationTransactionTests.PrepareEmptyFixture(6, false, original,
                workload.Raw, workload.Whole, workload.Canonical);
        }

        private static TextAsset Asset(string path) => AssetDatabase.LoadAssetAtPath<TextAsset>(path);

    }
}
#endif
