#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public class DetachedCanonicalWriteAuthorityTests
    {
        [TestCase(7, FloorRouteConnectionKind.PhysicalCorridor, 43)]
        [TestCase(6, FloorRouteConnectionKind.DirectDoorway, 42)]
        public void PhysicalTailDeletion_ReopenAndReconstructRetiringGeometry(int reconstructY,
            FloorRouteConnectionKind kind, int used)
        {
            Fixture fixture = CreateR2ForDeletion(7, "east");
            SavedSpatialFloor original = fixture.State.Floors[0];
            string completion = original.Layout.Nodes.Single(value => value.Kind == FloorRouteNodeKind.Completion).NodeId;
            string terminal = original.FixedStructures.Single(value => value.Kind ==
                FixedSpatialStructureKind.CompletionTerminal).FixedStructureInstanceId;
            string[] retired = original.Layout.Edges.Where(value => value.EdgeId.Contains(".room.player."))
                .Select(value => value.EdgeId).ToArray();
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Delete(DeletionPreview(fixture))));
            FloorRouteEdge repaired = fixture.State.Floors[0].Layout.Edges.Single(value =>
                value.DestinationNodeId == completion);
            CollectionAssert.AreEqual(new[] { new TileCoordinate(1, 6) }, repaired.Footprint.OccupiedTiles);
            fixture.Reopen();
            byte[] before = fixture.Session.GetCurrentBytes();
            SaveData runtimeBefore = fixture.Runtime;
            StructuralEditPreview first = Preview(fixture, 0, reconstructY, "east");
            StructuralEditPreview second = Preview(fixture, 0, reconstructY, "east");
            Assert.That(first.IsValid, Is.True, string.Join(",", first.ReasonCodes));
            CollectionAssert.AreEqual(CanonicalSpatialSaveSerializer.Serialize(first.DetachedCandidate,
                fixture.Profile.Canonical).Value, CanonicalSpatialSaveSerializer.Serialize(second.DetachedCandidate,
                fixture.Profile.Canonical).Value);
            Assert.That(first.ConnectionKind, Is.EqualTo(kind));
            Assert.That(first.ResultingUsedFloorSpace, Is.EqualTo(used));
            Assert.That(first.ResultingRemainingFloorSpace, Is.EqualTo(60 - used));
            if (reconstructY == 6) Assert.That(first.OccupiedTiles, Does.Contain(new TileCoordinate(1, 6)));
            CollectionAssert.AreEqual(before, fixture.FileSystem.ReadAllBytes(fixture.ActivePath));
            Assert.That(fixture.Runtime, Is.SameAs(runtimeBefore));
            DetachedCanonicalWriteResult result = fixture.Execute(DetachedCanonicalMutationRequest.Construct(first));
            AssertCandidateSuccess(fixture, result);
            fixture.Accept(result); fixture.Reopen();
            SavedSpatialFloor after = fixture.State.Floors[0];
            Assert.That(after.Layout.Rooms.Select(value => value.RoomInstanceId),
                Does.Contain("compat.floor.00.room.player.0001").And.Not.Contain("compat.floor.00.room.player.0000"));
            Assert.That(after.Layout.Nodes.Select(value => value.NodeId),
                Does.Contain("compat.floor.00.room.player.0001.node").And.Not.Contain("compat.floor.00.room.player.0000.node"));
            Assert.That(after.Layout.Edges.Any(value => retired.Contains(value.EdgeId) ||
                value.EdgeId == repaired.EdgeId), Is.False);
            Assert.That(after.Layout.Edges.Count(value => value.EdgeId.StartsWith("compat.floor.00.room.player.0001.edge.")), Is.EqualTo(2));
            Assert.That(after.Layout.Nodes.Single(value => value.Kind == FloorRouteNodeKind.Completion).NodeId, Is.EqualTo(completion));
            Assert.That(after.FixedStructures.Single(value => value.Kind ==
                FixedSpatialStructureKind.CompletionTerminal).FixedStructureInstanceId, Is.EqualTo(terminal));
            Assert.That(after.FixedStructures.Single(value => value.Kind ==
                FixedSpatialStructureKind.CompletionTerminal).Anchor, Is.EqualTo(new TileCoordinate(4, reconstructY)));
            Assert.That(after.FixedStructures.Single(value => value.Kind ==
                FixedSpatialStructureKind.CompletionTerminal).Orientation, Is.EqualTo(CardinalOrientation.Ninety));
            Assert.That(fixture.State.LifecycleAndOwnership.Floors.Single().NextNativeRoomOrdinal, Is.EqualTo(2));
            Assert.That(fixture.State.LifecycleAndOwnership.Floors.Single().NextNativeEdgeOrdinal, Is.EqualTo(1));
            Assert.That(CanonicalSpatialSaveContracts.Validate(fixture.State, fixture.Profile.Canonical.Spatial, true).IsValid, Is.True);
        }

        [Test]
        public void UnrelatedProductionCorridorOverlapPublishesAndPersistsNothing()
        {
            Fixture fixture = CreateR1();
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Construct(Preview(fixture, 8, 2, "north"))));
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                MvpDungeonPlacementIds.SkeletonOptionId, "compat.floor.00.room.player.0000")));
            fixture.Reopen();
            SavedSpatialFloor floor = fixture.State.Floors[0];
            Assert.That(FloorLayoutValidator.Validate(floor.Layout, fixture.Production.Catalog.Floors[0],
                fixture.Production.Catalog.Rooms, fixture.Production.Catalog.Corridors,
                new SpatialValidationWorkloadLimits(fixture.Profile.Canonical.Spatial.MaximumMaterializedTiles),
                floor.FixedStructures, fixture.Production.Catalog.FixedStructures).IsValid, Is.True);
            string completion = floor.Layout.Nodes.Single(value => value.Kind == FloorRouteNodeKind.Completion).NodeId;
            FloorRouteEdge surviving = floor.Layout.Edges.Single(value =>
                value.ConnectionKind == FloorRouteConnectionKind.PhysicalCorridor);
            Assert.That(surviving.DestinationNodeId, Is.Not.EqualTo(completion));
            CollectionAssert.AreEqual(new[] { new TileCoordinate(4, 3), new TileCoordinate(5, 3),
                new TileCoordinate(6, 3), new TileCoordinate(7, 3) }, surviving.Footprint.OccupiedTiles);
            byte[] before = fixture.Session.GetCurrentBytes();
            byte[] canonicalBefore = CanonicalSpatialSaveSerializer.Serialize(fixture.State, fixture.Profile.Canonical).Value;
            SaveData runtime = fixture.Runtime;
            var session = fixture.Session;
            var state = fixture.State;
            var preview = StructuralEditService.Preview(fixture.State, new StructuralConstructionRequest {
                RoomDefinitionId = "spatial.room.rectangle", Anchor = new TileCoordinate(4, 1),
                Orientation = CardinalOrientation.Zero, TerminalConnectionPointId = "north" },
                fixture.Production, fixture.Compatibility, fixture.Configuration, fixture.Profile.Canonical);
            Assert.That(preview.IsValid, Is.False);
            Assert.That(preview.ReasonCodes, Does.Contain(StructuralEditService.CorridorOverlapReason));
            Assert.That(preview.DetachedCandidate, Is.Null);
            var refused = fixture.Execute(DetachedCanonicalMutationRequest.Construct(preview));
            Assert.That(refused.IsSuccess, Is.False);
            // Invalid previews carry no committable intent; the authority also fails closed.
            Assert.That(refused.Reason, Is.EqualTo(StructuralEditService.StalePreviewReason));
            Assert.That(refused.RuntimeProjection, Is.Null); Assert.That(refused.Session, Is.Null);
            Assert.That(fixture.Runtime, Is.SameAs(runtime)); Assert.That(fixture.Session, Is.SameAs(session));
            Assert.That(fixture.State, Is.SameAs(state));
            CollectionAssert.AreEqual(before, fixture.FileSystem.ReadAllBytes(fixture.ActivePath));
            CollectionAssert.AreEqual(before, fixture.Session.GetCurrentBytes());
            // The complete canonical snapshot includes ownership, topology, and both high waters.
            CollectionAssert.AreEqual(canonicalBefore,
                CanonicalSpatialSaveSerializer.Serialize(fixture.State, fixture.Profile.Canonical).Value);
            CollectionAssert.AreEqual(canonicalBefore,
                CanonicalSpatialSaveSerializer.Serialize(runtime.validatedCanonicalSpatialState, fixture.Profile.Canonical).Value);
            fixture.Reopen();
            CollectionAssert.AreEqual(canonicalBefore,
                CanonicalSpatialSaveSerializer.Serialize(fixture.State, fixture.Profile.Canonical).Value);
        }

        [TestCase(Gd66DetachedSpatialMigrationTransactionTests.OperationType.Write, 2)]
        [TestCase(Gd66DetachedSpatialMigrationTransactionTests.OperationType.Replace, 1)]
        [TestCase(Gd66DetachedSpatialMigrationTransactionTests.OperationType.Flush, 1)]
        public void ReconstructionFailureRetainsRepairedEdgeAndPublishesNothing(
            Gd66DetachedSpatialMigrationTransactionTests.OperationType operation, int occurrence)
        {
            Fixture fixture = CreateR2ForDeletion(7, "east");
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Delete(DeletionPreview(fixture))));
            StructuralEditPreview preview = Preview(fixture, 0, 7, "east");
            Assert.That(preview.IsValid, Is.True, string.Join(",", preview.ReasonCodes));
            byte[] before = fixture.Session.GetCurrentBytes(); SaveData runtime = fixture.Runtime;
            fixture.FileSystem.EnableFailure(operation, occurrence);
            DetachedCanonicalWriteResult result = fixture.Execute(DetachedCanonicalMutationRequest.Construct(preview));
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.RuntimeProjection, Is.Null); Assert.That(result.Session, Is.Null);
            Assert.That(fixture.Runtime, Is.SameAs(runtime));
            CollectionAssert.AreEqual(before, fixture.FileSystem.ReadAllBytes(fixture.ActivePath));
            CollectionAssert.AreEqual(before, fixture.Session.GetCurrentBytes());
            fixture.FileSystem.DisableFailure();
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Construct(preview)));
            fixture.Reopen();
            Assert.That(fixture.State.LifecycleAndOwnership.Floors.Single().NextNativeRoomOrdinal, Is.EqualTo(2));
        }

        [TestCase(4)]
        [TestCase(5)]
        public void ProductionBasicReplacementWithLargeDescendantPersistsExactRelationship(int x)
        {
            Fixture fixture = CreateR1();
            StructuralEditPreview build = StructuralEditService.Preview(fixture.State,
                new StructuralConstructionRequest { RoomDefinitionId = "spatial.room.large_chamber",
                    Anchor = new TileCoordinate(x, 1), Orientation = CardinalOrientation.Zero,
                    TerminalConnectionPointId = "north" }, fixture.Production, fixture.Compatibility,
                fixture.Configuration, fixture.Profile.Canonical);
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Construct(build)));
            string basic = fixture.State.Floors[0].Layout.Rooms.Single(value => value.RoomDefinitionId ==
                "spatial.room.basic").RoomInstanceId;
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                MvpDungeonPlacementIds.SkeletonOptionId, basic)));
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.TrapCategoryId,
                MvpDungeonPlacementIds.SpikeTrapOptionId, "compat.floor.00.room.player.0000")));
            SavedSpatialFloor before = fixture.State.Floors[0];
            var preview = StructuralRenovationService.PreviewReplacement(fixture.State,
                new StructuralReplacementRequest { RoomInstanceId = basic, RoomDefinitionId = "spatial.room.rectangle" },
                fixture.Production, fixture.Compatibility, fixture.Configuration, fixture.Profile.Canonical);
            Assert.That(preview.IsValid, Is.True, string.Join(",", preview.ReasonCodes));
            DetachedCanonicalWriteResult result = fixture.Execute(DetachedCanonicalMutationRequest.Replace(preview));
            AssertCandidateSuccess(fixture, result);
            fixture.Accept(result); fixture.Reopen();
            SavedSpatialFloor after = fixture.State.Floors[0];
            Assert.That(after.Layout.Rooms.Single(value => value.RoomDefinitionId == "spatial.room.large_chamber").Anchor,
                Is.EqualTo(new TileCoordinate(x - 1, 2)));
            CollectionAssert.AreEqual(before.RoomContents.Assignments.Select(value => value.AssignmentId),
                after.RoomContents.Assignments.Select(value => value.AssignmentId));
            CollectionAssert.AreEqual(before.Layout.Nodes.Select(value => value.NodeId), after.Layout.Nodes.Select(value => value.NodeId));
            CollectionAssert.AreEqual(before.Layout.Edges.Select(value => value.EdgeId), after.Layout.Edges.Select(value => value.EdgeId));
            Assert.That(fixture.State.LifecycleAndOwnership.Floors.Single().NextNativeRoomOrdinal, Is.EqualTo(1));
            Assert.That(fixture.State.LifecycleAndOwnership.Floors.Single().NextNativeEdgeOrdinal, Is.Zero);
        }

        [Test]
        public void StructuralDirectDoorwayCommitPersistsPublishesAndReopens()
        {
            Fixture fixture = CreateR1();
            SaveData runtimeBefore = fixture.Runtime;
            StructuralEditPreview preview = Preview(fixture, 0, 6, "north");

            DetachedCanonicalWriteResult result = fixture.Execute(
                DetachedCanonicalMutationRequest.Construct(preview));

            AssertCandidateSuccess(fixture, result);
            Assert.That(runtimeBefore.validatedCanonicalSpatialState.Floors[0].Layout.Rooms,
                Has.Length.EqualTo(1));
            SavedSpatialFloor floor = result.Validation.State.Floors[0];
            Assert.That(floor.Layout.Rooms, Has.Length.EqualTo(2));
            Assert.That(CanonicalMvpRouteProjection.InspectWithProductionContent(
                result.RuntimeProjection, fixture.Production).Rooms, Has.Length.EqualTo(2));
            Assert.That(floor.Layout.Edges.Single(value => value.EdgeId.EndsWith(".edge.incoming"))
                .ConnectionKind, Is.EqualTo(FloorRouteConnectionKind.DirectDoorway));
            FloorLayoutValidationResult layout = FloorLayoutValidator.Validate(floor.Layout,
                fixture.Production.Catalog.Floors[0], fixture.Production.Catalog.Rooms,
                fixture.Production.Catalog.Corridors,
                new SpatialValidationWorkloadLimits(fixture.Profile.Canonical.Spatial.MaximumMaterializedTiles),
                floor.FixedStructures, fixture.Production.Catalog.FixedStructures);
            Assert.That(layout.Capacity.UsedFloorSpaceCapacity, Is.EqualTo(42));
            DetachedCanonicalSaveSessionResult reopened = DetachedCanonicalSaveSession.Open(
                fixture.FileSystem.ReadAllBytes(fixture.ActivePath), fixture.Context, fixture.Profile);
            Assert.That(reopened.IsSuccess, Is.True, reopened.Reason);
            Assert.That(reopened.Session.GetCurrentBytes(), Is.EqualTo(result.GetPersistedBytes()));
            DetachedCompleteSaveValidationResult reopenedValidation =
                DetachedCompleteSaveContract.ParseValidateAndRoundTrip(
                    reopened.Session.GetCurrentBytes(), fixture.Context);
            Assert.That(reopenedValidation.State.Floors[0].Layout.Rooms[1].RoomInstanceId,
                Is.EqualTo(floor.Layout.Rooms[1].RoomInstanceId));
            Assert.That(reopenedValidation.State.Floors[0].FixedStructures.Single(value =>
                value.FixedStructureDefinitionId == "spatial.fixed.completion_terminal").Anchor,
                Is.EqualTo(floor.FixedStructures.Single(value =>
                    value.FixedStructureDefinitionId == "spatial.fixed.completion_terminal").Anchor));
        }

        [TestCase(6, "north", FloorRouteConnectionKind.DirectDoorway, 0)]
        [TestCase(7, "east", FloorRouteConnectionKind.PhysicalCorridor, 1)]
        public void StructuralDeletionCommitPersistsAndReopensInverseTail(int targetY,
            string terminalPoint, FloorRouteConnectionKind expectedKind, int expectedCorridorTiles)
        {
            Fixture fixture = CreateR1();
            DetachedCanonicalWriteResult construction = fixture.Execute(
                DetachedCanonicalMutationRequest.Construct(Preview(fixture, 0, targetY, terminalPoint)));
            fixture.Accept(construction);
            SavedSpatialFloor before = fixture.State.Floors[0];
            RoomSpatialInstance target = before.Layout.Rooms.Single(room =>
                room.RoomInstanceId == "compat.floor.00.room.player.0000");
            FloorRouteNode targetNode = before.Layout.Nodes.Single(node => node.RoomInstanceId == target.RoomInstanceId);
            FloorRouteNode completion = before.Layout.Nodes.Single(node => node.Kind == FloorRouteNodeKind.Completion);
            string terminalId = before.FixedStructures.Single(value =>
                value.Kind == FixedSpatialStructureKind.CompletionTerminal).FixedStructureInstanceId;
            string[] retiredEdges = before.Layout.Edges.Where(edge => edge.SourceNodeId == targetNode.NodeId ||
                edge.DestinationNodeId == targetNode.NodeId).Select(edge => edge.EdgeId).ToArray();
            StructuralEditPreview deletion = StructuralDeletionService.Preview(fixture.State,
                new StructuralDeletionRequest { TargetRoomInstanceId = target.RoomInstanceId }, fixture.RemovalPolicy,
                fixture.Production, fixture.Configuration, fixture.Profile.Canonical);
            Assert.That(deletion.IsValid, Is.True, string.Join(",", deletion.ReasonCodes));

            DetachedCanonicalWriteResult result = fixture.Execute(DetachedCanonicalMutationRequest.Delete(deletion));

            AssertCandidateSuccess(fixture, result);
            SavedSpatialFloor reopened = result.Validation.State.Floors[0];
            Assert.That(reopened.Layout.Rooms.Any(room => room.RoomInstanceId == target.RoomInstanceId), Is.False);
            Assert.That(reopened.Layout.Nodes.Any(node => node.NodeId == targetNode.NodeId), Is.False);
            Assert.That(reopened.Layout.Nodes.Single(node => node.Kind == FloorRouteNodeKind.Completion).NodeId,
                Is.EqualTo(completion.NodeId));
            Assert.That(reopened.FixedStructures.Single(value => value.Kind ==
                FixedSpatialStructureKind.CompletionTerminal).FixedStructureInstanceId, Is.EqualTo(terminalId));
            Assert.That(reopened.Layout.Edges.Any(edge => retiredEdges.Contains(edge.EdgeId)), Is.False);
            FloorRouteEdge repaired = reopened.Layout.Edges.Single(edge => edge.DestinationNodeId == completion.NodeId);
            Assert.That(repaired.EdgeId, Does.StartWith(reopened.FloorInstanceId + ".edge.native."));
            Assert.That(repaired.ConnectionKind, Is.EqualTo(expectedKind));
            Assert.That(repaired.Footprint?.OccupiedTiles?.Length ?? 0, Is.EqualTo(expectedCorridorTiles));
            DetachedCanonicalSaveSessionResult durable = DetachedCanonicalSaveSession.Open(
                fixture.FileSystem.ReadAllBytes(fixture.ActivePath), fixture.Context, fixture.Profile);
            Assert.That(durable.IsSuccess, Is.True, durable.Reason);
        }

        [Test]
        public void StructuralDeletionPersistenceFailurePublishesNothingAndPreservesOwnershipAndLifecycle()
        {
            Fixture fixture = CreateR2ForDeletion(6); string target = "compat.floor.00.room.player.0000";
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Place(
                MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.SkeletonOptionId, target)));
            StructuralEditPreview preview = DeletionPreview(fixture);
            byte[] before = fixture.FileSystem.ReadAllBytes(fixture.ActivePath);
            DetachedCanonicalSaveSession sessionBefore = fixture.Session; SaveData runtimeBefore = fixture.Runtime;
            SavedSpatialFloor floorBefore = fixture.State.Floors[0];
            FloorRouteNode node = floorBefore.Layout.Nodes.Single(value => value.RoomInstanceId == target);
            string[] edges = floorBefore.Layout.Edges.Where(value => value.SourceNodeId == node.NodeId ||
                value.DestinationNodeId == node.NodeId).Select(value => value.EdgeId).ToArray();
            long edgeHighWater = fixture.State.LifecycleAndOwnership.Floors.Single().NextNativeEdgeOrdinal;
            fixture.FileSystem.EnableFailure(
                Gd66DetachedSpatialMigrationTransactionTests.OperationType.Write, 2);

            DetachedCanonicalWriteResult result = fixture.Execute(DetachedCanonicalMutationRequest.Delete(preview));

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.RuntimeProjection, Is.Null); Assert.That(result.Session, Is.Null);
            Assert.That(fixture.Session, Is.SameAs(sessionBefore)); Assert.That(fixture.Runtime, Is.SameAs(runtimeBefore));
            CollectionAssert.AreEqual(before, fixture.FileSystem.ReadAllBytes(fixture.ActivePath));
            DetachedCompleteSaveValidationResult durable = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(
                fixture.FileSystem.ReadAllBytes(fixture.ActivePath), fixture.Context);
            Assert.That(durable.State.Floors[0].Layout.Rooms.Any(value => value.RoomInstanceId == target), Is.True);
            Assert.That(durable.State.Floors[0].Layout.Nodes.Any(value => value.NodeId == node.NodeId), Is.True);
            Assert.That(durable.State.Floors[0].Layout.Edges.Count(value => edges.Contains(value.EdgeId)), Is.EqualTo(2));
            Assert.That(durable.State.LifecycleAndOwnership.ReturnedContents, Is.Empty);
            Assert.That(durable.State.LifecycleAndOwnership.Floors.Single().NextNativeEdgeOrdinal,
                Is.EqualTo(edgeHighWater));
        }

        [Test]
        public void StructuralDeletionReturnedCustodySurvivesCompleteSaveReopen()
        {
            Fixture fixture = CreateR2ForDeletion(6); string target = "compat.floor.00.room.player.0000";
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Place(
                MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.SkeletonOptionId, target)));
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Place(
                MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId, target)));
            RoomContentAssignment[] assigned = fixture.State.Floors[0].RoomContents.Assignments.ToArray();

            CombatC2Tests.SetState(fixture,8,false,fixture.Runtime.structureRuntime.ManaReserve);

            DetachedCanonicalWriteResult result = fixture.Execute(
                DetachedCanonicalMutationRequest.Delete(DeletionPreview(fixture)));

            AssertCandidateSuccess(fixture, result);
            DetachedCompleteSaveValidationResult durable = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(
                fixture.FileSystem.ReadAllBytes(fixture.ActivePath), fixture.Context);
            Assert.That(durable.IsValid, Is.True); Assert.That(SaveMigration.LatestSchemaVersion, Is.EqualTo(CanonicalSaveSchemaVersions.CurrentWritableTarget));
            Assert.That(durable.State.Floors[0].RoomContents.Assignments.Any(value =>
                assigned.Select(item => item.AssignmentId).Contains(value.AssignmentId)), Is.False);
            foreach (RoomContentAssignment expected in assigned)
            {
                ReturnedStructuralContent returned = durable.State.LifecycleAndOwnership.ReturnedContents.Single(
                    value => value.AssignmentId == expected.AssignmentId);
                Assert.That(returned.CategoryId, Is.EqualTo(expected.CategoryId));
                Assert.That(returned.OptionId, Is.EqualTo(expected.OptionId));
                Assert.That(returned.Sequence, Is.EqualTo(expected.Sequence));
                Assert.That(returned.RemovalDisposition,
                    Is.EqualTo(StructuralContentRemovalDisposition.ReturnToPlayerCustody));
            }
            Assert.That(result.RuntimeProjection, Is.Not.Null);
            var retained=durable.MonsterContinuity.Records.Single();
            Assert.That(retained.AssignmentId,Is.EqualTo(assigned.Single(a=>a.CategoryId==MvpDungeonPlacementIds.MonsterCategoryId).AssignmentId));
            Assert.That(retained.Health,Is.EqualTo(8)); Assert.That(retained.Level,Is.EqualTo(1)); Assert.That(retained.RevivalRequired,Is.False);
            fixture.Accept(result); fixture.Reopen();
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Redeploy(retained.AssignmentId,fixture.State.Floors[0].Layout.Rooms.Single().RoomInstanceId)));
            fixture.Reopen(); var redeployed=fixture.Runtime.monsterContinuity.Records.Single();
            Assert.That(redeployed.AssignmentId,Is.EqualTo(retained.AssignmentId)); Assert.That(redeployed.Level,Is.EqualTo(1));
            Assert.That(redeployed.Health,Is.EqualTo(8)); Assert.That(redeployed.RevivalRequired,Is.False);
        }

        [Test]
        public void StructuralDeletionOldPreviewIsStaleAfterDurableContentWrite()
        {
            Fixture fixture = CreateR2ForDeletion(6); StructuralEditPreview preview = DeletionPreview(fixture);
            string target = "compat.floor.00.room.player.0000";
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Place(
                MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.SkeletonOptionId, target)));
            byte[] intervening = fixture.FileSystem.ReadAllBytes(fixture.ActivePath);

            DetachedCanonicalWriteResult stale = fixture.Execute(DetachedCanonicalMutationRequest.Delete(preview));

            Assert.That(stale.IsSuccess, Is.False);
            Assert.That(stale.Reason, Is.EqualTo(StructuralEditService.StalePreviewReason));
            Assert.That(stale.RuntimeProjection, Is.Null);
            CollectionAssert.AreEqual(intervening, fixture.FileSystem.ReadAllBytes(fixture.ActivePath));
            Assert.That(fixture.State.Floors[0].RoomContents.Assignments.Single().OptionId,
                Is.EqualTo(MvpDungeonPlacementIds.SkeletonOptionId));
            Assert.That(fixture.State.LifecycleAndOwnership.ReturnedContents, Is.Empty);
        }

        [Test]
        public void NativeConstructionAfterDeletionNeverReusesRetiredStructuralIdentities()
        {
            Fixture fixture = CreateR2ForDeletion(6); SavedSpatialFloor before = fixture.State.Floors[0];
            string retiredRoom = "compat.floor.00.room.player.0000";
            string retiredNode = before.Layout.Nodes.Single(value => value.RoomInstanceId == retiredRoom).NodeId;
            string[] retiredEdges = before.Layout.Edges.Where(value => value.SourceNodeId == retiredNode ||
                value.DestinationNodeId == retiredNode).Select(value => value.EdgeId).ToArray();
            int roomHighWater = fixture.State.LifecycleAndOwnership.Floors.Single().NextNativeRoomOrdinal;
            DetachedCanonicalWriteResult deletion = fixture.Execute(
                DetachedCanonicalMutationRequest.Delete(DeletionPreview(fixture)));
            fixture.Accept(deletion);
            string replacementEdge = fixture.State.Floors[0].Layout.Edges.Single(value =>
                value.EdgeId.Contains(".edge.native.")).EdgeId;

            DetachedCanonicalWriteResult construction = fixture.Execute(
                DetachedCanonicalMutationRequest.Construct(Preview(fixture, 0, 6, "north")));
            fixture.Accept(construction);

            SavedSpatialFloor after = fixture.State.Floors[0]; RoomSpatialInstance created = after.Layout.Rooms.Single(
                value => value.RoomInstanceId != before.Layout.Rooms.Single(r => r.RoomInstanceId != retiredRoom).RoomInstanceId);
            Assert.That(created.RoomInstanceId, Is.Not.EqualTo(retiredRoom));
            Assert.That(after.Layout.Nodes.Single(value => value.RoomInstanceId == created.RoomInstanceId).NodeId,
                Is.Not.EqualTo(retiredNode));
            Assert.That(after.Layout.Edges.Any(value => retiredEdges.Contains(value.EdgeId)), Is.False);
            Assert.That(after.Layout.Edges.Any(value => value.EdgeId == replacementEdge), Is.False);
            Assert.That(fixture.State.LifecycleAndOwnership.Floors.Single().NextNativeRoomOrdinal,
                Is.GreaterThan(roomHighWater));
            Assert.That(fixture.State.LifecycleAndOwnership.Floors.Single().NextNativeEdgeOrdinal,
                Is.GreaterThanOrEqualTo(deletion.Validation.State.LifecycleAndOwnership.Floors.Single().NextNativeEdgeOrdinal));
            Assert.That(DetachedCanonicalSaveSession.Open(fixture.FileSystem.ReadAllBytes(fixture.ActivePath),
                fixture.Context, fixture.Profile).IsSuccess, Is.True);
        }

        [Test]
        public void StructuralPhysicalCorridorCommitPersistsFootprint()
        {
            Fixture fixture = CreateR1();
            StructuralEditPreview preview = Preview(fixture, 5, 2, "east");

            DetachedCanonicalWriteResult result = fixture.Execute(
                DetachedCanonicalMutationRequest.Construct(preview));

            AssertCandidateSuccess(fixture, result);
            SavedSpatialFloor floor = result.Validation.State.Floors[0];
            FloorRouteEdge incoming = floor.Layout.Edges.Single(value =>
                value.EdgeId.EndsWith(".edge.incoming"));
            Assert.That(incoming.ConnectionKind, Is.EqualTo(FloorRouteConnectionKind.PhysicalCorridor));
            Assert.That(incoming.CorridorDefinitionId, Is.EqualTo("spatial.corridor.straight_stone"));
            CollectionAssert.AreEqual(new[] { new TileCoordinate(4, 3) },
                incoming.Footprint.OccupiedTiles);
            Assert.That(floor.Layout.Edges.Single(value => value.EdgeId.EndsWith(".edge.terminal"))
                .ConnectionKind, Is.EqualTo(FloorRouteConnectionKind.DirectDoorway));
            Assert.That(preview.ResultingUsedFloorSpace, Is.EqualTo(43));
            FloorLayoutValidationResult layout = FloorLayoutValidator.Validate(floor.Layout,
                fixture.Production.Catalog.Floors[0], fixture.Production.Catalog.Rooms,
                fixture.Production.Catalog.Corridors,
                new SpatialValidationWorkloadLimits(fixture.Profile.Canonical.Spatial.MaximumMaterializedTiles),
                floor.FixedStructures, fixture.Production.Catalog.FixedStructures);
            Assert.That(layout.Capacity.UsedFloorSpaceCapacity, Is.EqualTo(43));
            DetachedCanonicalSaveSessionResult reopened = DetachedCanonicalSaveSession.Open(
                fixture.FileSystem.ReadAllBytes(fixture.ActivePath), fixture.Context, fixture.Profile);
            Assert.That(reopened.IsSuccess, Is.True, reopened.Reason);
            DetachedCompleteSaveValidationResult validation =
                DetachedCompleteSaveContract.ParseValidateAndRoundTrip(
                    reopened.Session.GetCurrentBytes(), fixture.Context);
            FloorRouteEdge reopenedIncoming = validation.State.Floors[0].Layout.Edges.Single(value =>
                value.EdgeId == incoming.EdgeId);
            CollectionAssert.AreEqual(incoming.Footprint.OccupiedTiles,
                reopenedIncoming.Footprint.OccupiedTiles);
        }

        [Test]
        public void StructuralPreviewBecomesStaleAfterDurableContentWrite()
        {
            Fixture fixture = CreateR1();
            StructuralEditPreview preview = Preview(fixture, 0, 6, "north");
            string roomId = fixture.State.Floors[0].Layout.Rooms[0].RoomInstanceId;
            DetachedCanonicalWriteResult content = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.SkeletonOptionId, roomId));
            fixture.Accept(content);
            byte[] intervening = fixture.FileSystem.ReadAllBytes(fixture.ActivePath);

            DetachedCanonicalWriteResult stale = fixture.Execute(
                DetachedCanonicalMutationRequest.Construct(preview));

            Assert.That(stale.IsSuccess, Is.False);
            Assert.That(stale.Reason, Is.EqualTo(StructuralEditService.StalePreviewReason));
            CollectionAssert.AreEqual(intervening, fixture.FileSystem.ReadAllBytes(fixture.ActivePath));
            Assert.That(fixture.State.Floors[0].RoomContents.Assignments.Single().OptionId,
                Is.EqualTo(MvpDungeonPlacementIds.SkeletonOptionId));
            Assert.That(fixture.State.Floors[0].Layout.Rooms, Has.Length.EqualTo(1));
        }

        [Test]
        public void StructuralPersistenceFailurePublishesNothingAndPreservesDurableBytes()
        {
            Fixture fixture = CreateR1();
            StructuralEditPreview preview = Preview(fixture, 0, 6, "north");
            byte[] before = fixture.FileSystem.ReadAllBytes(fixture.ActivePath);
            DetachedCanonicalSaveSession sessionBefore = fixture.Session;
            SaveData runtimeBefore = fixture.Runtime;
            fixture.FileSystem.EnableFailure(
                Gd66DetachedSpatialMigrationTransactionTests.OperationType.Write, 2);

            DetachedCanonicalWriteResult result = fixture.Execute(
                DetachedCanonicalMutationRequest.Construct(preview));

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Reason, Is.EqualTo(DetachedCanonicalWriteAuthority.AtomicSaveFailedReason));
            Assert.That(result.RuntimeProjection, Is.Null);
            Assert.That(result.Session, Is.Null);
            CollectionAssert.AreEqual(before, fixture.FileSystem.ReadAllBytes(fixture.ActivePath));
            Assert.That(fixture.Session, Is.SameAs(sessionBefore));
            Assert.That(fixture.Runtime, Is.SameAs(runtimeBefore));
            Assert.That(fixture.State.Floors[0].Layout.Rooms, Has.Length.EqualTo(1));
        }

        [Test]
        public void EmptyExplicitBasicCreatesDeterministicProductionStarter()
        {
            Fixture fixture = Create();
            DetachedCanonicalMutationRequest request = DetachedCanonicalMutationRequest.Place(
                MvpDungeonPlacementIds.RoomCategoryId, MvpDungeonPlacementIds.BasicRoomOptionId);

            DetachedCanonicalMutationResult first = fixture.Prepare(request);
            DetachedCanonicalMutationResult second = fixture.Prepare(request);

            Assert.That(first.IsSuccess, Is.True, first.Reason);
            Assert.That(first.ApplyExplicitRoomEffect, Is.True);
            Assert.That(first.State.Floors.Length, Is.EqualTo(1));
            Assert.That(first.State.Floors[0].Layout.Rooms.Length, Is.EqualTo(1));
            Assert.That(first.State.Floors[0].RoomContents.RoomSemantics[0].LegacyRoomOriginKind,
                Is.EqualTo(LegacyRoomOriginKind.CanonicalPlayerPlaced));
            Assert.That(CanonicalSpatialSaveSerializer.Serialize(first.State, fixture.Profile.Canonical).Value,
                Is.EqualTo(CanonicalSpatialSaveSerializer.Serialize(second.State, fixture.Profile.Canonical).Value));
        }

        [TestCase("placement.category.monster", "placement.option.monster.skeleton")]
        [TestCase("placement.category.trap", "placement.option.trap.spike")]
        [TestCase("placement.category.loot_node", "placement.option.loot_node.basic")]
        public void ContentFirstCreatesImplicitContainerWithoutRoomEffect(string category, string option)
        {
            Fixture fixture = Create();

            DetachedCanonicalMutationResult result = fixture.Prepare(
                DetachedCanonicalMutationRequest.Place(category, option));

            Assert.That(result.IsSuccess, Is.True, result.Reason);
            SavedSpatialFloor floor = result.State.Floors[0];
            Assert.That(floor.RoomContents.RoomSemantics[0].LegacyRoomOriginKind,
                Is.EqualTo(LegacyRoomOriginKind.ImplicitCompatibilityContainer));
            Assert.That(floor.RoomContents.Assignments.Single().OptionId, Is.EqualTo(option));
            Assert.That(result.ApplyExplicitRoomEffect, Is.False);
        }

        [Test]
        public void SameCategoryContentsAppendDeterministicallyAndFullCapacityRejectsWithoutMutation()
        {
            Fixture fixture = Create();
            DetachedCanonicalMutationResult room = fixture.Prepare(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));
            string roomId = room.State.Floors[0].Layout.Rooms[0].RoomInstanceId;
            DetachedCanonicalMutationResult skeleton = DetachedCanonicalSpatialMutation.Prepare(room.State,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.SkeletonOptionId, roomId), fixture.Production,
                fixture.Compatibility, fixture.Configuration, fixture.Profile.Canonical);
            RoomContentAssignment firstBefore = skeleton.State.Floors[0].RoomContents.Assignments.Single();
            string firstId = firstBefore.AssignmentId;
            long firstSequence = firstBefore.Sequence;
            DetachedCanonicalMutationResult goblin = DetachedCanonicalSpatialMutation.Prepare(skeleton.State,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.GoblinOptionId, roomId), fixture.Production,
                fixture.Compatibility, fixture.Configuration, fixture.Profile.Canonical);

            Assert.That(skeleton.IsSuccess, Is.True, skeleton.Reason);
            Assert.That(goblin.IsSuccess, Is.True, goblin.Reason);
            RoomContentAssignment[] monsters = goblin.State.Floors[0].RoomContents.Assignments
                .Where(value => value.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId).ToArray();
            Assert.That(monsters, Has.Length.EqualTo(2));
            CollectionAssert.AreEqual(new[]
            {
                MvpDungeonPlacementIds.SkeletonOptionId,
                MvpDungeonPlacementIds.GoblinOptionId
            }, monsters.Select(value => value.OptionId).ToArray());
            CollectionAssert.AreEqual(new long[] { 0, 1 }, monsters.Select(value => value.Sequence).ToArray());
            Assert.That(monsters.Select(value => value.AssignmentId).Distinct().Count(), Is.EqualTo(2));
            Assert.That(monsters[0].AssignmentId, Does.EndWith(".content.monster.0000"));
            Assert.That(monsters[1].AssignmentId, Does.EndWith(".content.monster.0001"));
            Assert.That(monsters[0].AssignmentId, Is.EqualTo(firstId));
            Assert.That(monsters[0].Sequence, Is.EqualTo(firstSequence));
            Assert.That(goblin.State.Floors[0].RoomContents.NextSequence, Is.EqualTo(2));
            Assert.That(CanonicalRoomCapacityResolver.TryResolve(fixture.Production,
                goblin.State.Floors[0].Layout.Rooms[0].RoomDefinitionId,
                out MvpRoomSlotCapacity capacity, out string capacityReason), Is.True, capacityReason);
            Assert.That(monsters.Length, Is.EqualTo(capacity.MonsterCapacity));
            byte[] beforeDuplicate = CanonicalSpatialSaveSerializer.Serialize(
                goblin.State, fixture.Profile.Canonical).Value;

            DetachedCanonicalMutationResult duplicate = DetachedCanonicalSpatialMutation.Prepare(goblin.State,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.SkeletonOptionId, roomId), fixture.Production,
                fixture.Compatibility, fixture.Configuration, fixture.Profile.Canonical);

            Assert.That(duplicate.IsNoOp, Is.False);
            Assert.That(duplicate.Reason, Is.EqualTo(DetachedSpatialMigrationPreparer.CapacityReason));
            Assert.That(CanonicalSpatialSaveSerializer.Serialize(goblin.State,
                fixture.Profile.Canonical).Value, Is.EqualTo(beforeDuplicate));
        }

        [Test]
        public void ThirdUniqueTrapIsRejectedAtProductionCapacityWithoutChangingBytes()
        {
            Fixture fixture = Create();
            DetachedCanonicalMutationResult room = fixture.Prepare(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));
            string roomId = room.State.Floors[0].Layout.Rooms[0].RoomInstanceId;
            DetachedCanonicalMutationResult first = DetachedCanonicalSpatialMutation.Prepare(room.State,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.TrapCategoryId,
                    MvpDungeonPlacementIds.SpikeTrapOptionId, roomId), fixture.Production,
                fixture.Compatibility, fixture.Configuration, fixture.Profile.Canonical);
            DetachedCanonicalMutationResult second = DetachedCanonicalSpatialMutation.Prepare(first.State,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.TrapCategoryId,
                    MvpDungeonPlacementIds.SnareTrapOptionId, roomId), fixture.Production,
                fixture.Compatibility, fixture.Configuration, fixture.Profile.Canonical);
            byte[] beforeThird = CanonicalSpatialSaveSerializer.Serialize(
                second.State, fixture.Profile.Canonical).Value;

            DetachedCanonicalMutationResult third = DetachedCanonicalSpatialMutation.Prepare(second.State,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.TrapCategoryId,
                    MvpDungeonPlacementIds.ChillingSigilOptionId, roomId), fixture.Production,
                fixture.Compatibility, fixture.Configuration, fixture.Profile.Canonical);

            Assert.That(first.IsSuccess, Is.True, first.Reason);
            Assert.That(second.IsSuccess, Is.True, second.Reason);
            Assert.That(third.IsSuccess, Is.False);
            Assert.That(third.Reason, Is.EqualTo(DetachedSpatialMigrationPreparer.CapacityReason));
            RoomContentAssignment[] traps = second.State.Floors[0].RoomContents.Assignments
                .Where(value => value.CategoryId == MvpDungeonPlacementIds.TrapCategoryId).ToArray();
            Assert.That(traps, Has.Length.EqualTo(2));
            CollectionAssert.AreEqual(new[]
            {
                MvpDungeonPlacementIds.SpikeTrapOptionId,
                MvpDungeonPlacementIds.SnareTrapOptionId
            }, traps.Select(value => value.OptionId).ToArray());
            Assert.That(CanonicalSpatialSaveSerializer.Serialize(second.State,
                fixture.Profile.Canonical).Value, Is.EqualTo(beforeThird));
        }

        [Test]
        public void WriteAuthorityPersistsTwoMonstersAndRejectsFullCapacityWithoutTouchingDisk()
        {
            Fixture fixture = Create();
            DetachedCanonicalWriteResult room = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));
            fixture.Accept(room);
            string roomId = fixture.State.Floors[0].Layout.Rooms[0].RoomInstanceId;
            DetachedCanonicalWriteResult skeleton = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.SkeletonOptionId, roomId));
            fixture.Accept(skeleton);
            RoomContentAssignment persistedFirst = fixture.State.Floors[0].RoomContents.Assignments.Single();
            string firstId = persistedFirst.AssignmentId;
            long firstSequence = persistedFirst.Sequence;

            DetachedCanonicalWriteResult goblin = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.GoblinOptionId, roomId));
            fixture.Accept(goblin);

            MvpOrderedRouteRoom projected = Route(fixture.State, fixture).Single();
            Assert.That(projected.Capacity.MonsterCapacity, Is.EqualTo(2));
            CollectionAssert.AreEqual(new[]
            {
                MvpDungeonPlacementIds.SkeletonOptionId,
                MvpDungeonPlacementIds.GoblinOptionId
            }, projected.AssignedMonsterOptionIds);
            RoomContentAssignment[] persisted = fixture.State.Floors[0].RoomContents.Assignments;
            Assert.That(persisted, Has.Length.EqualTo(2));
            Assert.That(persisted[0].AssignmentId, Is.EqualTo(firstId));
            Assert.That(persisted[0].Sequence, Is.EqualTo(firstSequence));
            CollectionAssert.AreEqual(new long[] { 0, 1 }, persisted.Select(value => value.Sequence).ToArray());
            Assert.That(persisted.Select(value => value.AssignmentId).Distinct().Count(), Is.EqualTo(2));
            byte[] committed = fixture.FileSystem.ReadAllBytes(fixture.ActivePath);
            DetachedCanonicalSaveSession committedSession = fixture.Session;

            DetachedCanonicalWriteResult duplicate = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.SkeletonOptionId, roomId));

            Assert.That(duplicate.IsNoOp, Is.False);
            Assert.That(duplicate.Reason, Is.EqualTo(DetachedSpatialMigrationPreparer.CapacityReason));
            Assert.That(duplicate.Session, Is.Null);
            Assert.That(fixture.Session, Is.SameAs(committedSession));
            Assert.That(fixture.FileSystem.ReadAllBytes(fixture.ActivePath), Is.EqualTo(committed));
        }

        [Test]
        public void FirstWritesRejectBogusRoomTargetWithoutMutation()
        {
            Fixture fixture = Create();
            byte[] before = CanonicalSpatialSaveSerializer.Serialize(fixture.State,
                fixture.Profile.Canonical).Value;

            DetachedCanonicalMutationResult room = fixture.Prepare(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId, "missing.room"));
            DetachedCanonicalMutationResult content = fixture.Prepare(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.SkeletonOptionId, "missing.room"));

            Assert.That(room.Reason,
                Is.EqualTo(DetachedCanonicalSpatialMutation.ValidationFailedReason));
            Assert.That(content.Reason,
                Is.EqualTo(DetachedCanonicalSpatialMutation.ValidationFailedReason));
            Assert.That(CanonicalSpatialSaveSerializer.Serialize(fixture.State,
                fixture.Profile.Canonical).Value, Is.EqualTo(before));
        }

        [Test]
        public void ImplicitContainerPromotesAndRetainsContentExactlyOnce()
        {
            Fixture fixture = Create();
            DetachedCanonicalMutationResult implicitState = fixture.Prepare(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.SkeletonOptionId));

            DetachedCanonicalMutationResult promoted = DetachedCanonicalSpatialMutation.Prepare(
                implicitState.State, DetachedCanonicalMutationRequest.Place(
                    MvpDungeonPlacementIds.RoomCategoryId, MvpDungeonPlacementIds.BasicRoomOptionId),
                fixture.Production, fixture.Compatibility, fixture.Configuration, fixture.Profile.Canonical);
            DetachedCanonicalMutationResult repeated = DetachedCanonicalSpatialMutation.Prepare(
                promoted.State, DetachedCanonicalMutationRequest.Place(
                    MvpDungeonPlacementIds.RoomCategoryId, MvpDungeonPlacementIds.BasicRoomOptionId),
                fixture.Production, fixture.Compatibility, fixture.Configuration, fixture.Profile.Canonical);

            Assert.That(promoted.IsSuccess, Is.True, promoted.Reason);
            Assert.That(promoted.ApplyExplicitRoomEffect, Is.True);
            Assert.That(promoted.State.Floors[0].RoomContents.Assignments.Single().OptionId,
                Is.EqualTo(MvpDungeonPlacementIds.SkeletonOptionId));
            Assert.That(repeated.IsNoOp, Is.True);
            Assert.That(repeated.ApplyExplicitRoomEffect, Is.False);
        }

        [TestCase(0)]
        [TestCase(1)]
        public void R2ContentMutationTargetsStableRoomIdentity(int targetIndex)
        {
            const string members = "\"mvpRoomSlotAssignments\":{\"Rooms\":[" +
                "{\"FloorIndex\":0,\"RoomIndex\":0,\"RoomOptionId\":\"placement.option.room.basic\"," +
                "\"MonsterOptionIds\":[],\"TrapOptionIds\":[],\"LootNodeOptionIds\":[]}," +
                "{\"FloorIndex\":0,\"RoomIndex\":1,\"RoomOptionId\":\"placement.option.room.basic\"," +
                "\"MonsterOptionIds\":[],\"TrapOptionIds\":[],\"LootNodeOptionIds\":[]}],\"NextRevision\":3}";
            Gd66DetachedSpatialMigrationTransactionTests.SemanticFixtureExecution run =
                Gd66DetachedSpatialMigrationTransactionTests.RunPopulatedSemanticFixture(
                    "writer-r2-" + targetIndex, 6, members);
            Assert.That(PhaseFourTestSupport.Upgrade(run.Attempt.Candidate.GetBytes(), run.Limits,
                out byte[] currentBytes), Is.True);
            DetachedCompleteSaveValidationResult current =
                DetachedCompleteSaveContract.ParseValidateAndRoundTrip(currentBytes, run.CurrentContext);
            Assert.That(current.IsValid, Is.True, current.Reason);
            DetachedCanonicalSpatialSaveState currentState = current.State;
            string target = currentState.Floors[0].Layout.Rooms[targetIndex].RoomInstanceId;
            byte[] otherBefore = CanonicalSpatialSaveSerializer.Serialize(currentState, run.Limits).Value;
            RunSimulationConfig config = LegacyGameplayConfigurationContract.Parse(run.LegacyBytes);

            DetachedCanonicalMutationResult result = DetachedCanonicalSpatialMutation.Prepare(currentState,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.SkeletonOptionId, target), run.Production,
                run.Compatibility, config, run.Limits);

            Assert.That(result.IsSuccess, Is.True, result.Reason);
            Assert.That(result.State.Floors[0].RoomContents.Assignments.Single().RoomInstanceId,
                Is.EqualTo(target));
            string other = currentState.Floors[0].Layout.Rooms[1 - targetIndex].RoomInstanceId;
            Assert.That(result.State.Floors[0].RoomContents.Assignments.Any(value =>
                value.RoomInstanceId == other), Is.False);
            Assert.That(CanonicalSpatialSaveSerializer.Serialize(currentState, run.Limits).Value,
                Is.EqualTo(otherBefore));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void LiveCanonicalTargetUsesSelectedRoomAuthorityNotEconomicSlot(int selectedRoom)
        {
            const string members = "\"mvpRoomSlotAssignments\":{\"Rooms\":[" +
                "{\"FloorIndex\":0,\"RoomIndex\":0,\"RoomOptionId\":\"placement.option.room.basic\"," +
                "\"MonsterOptionIds\":[],\"TrapOptionIds\":[],\"LootNodeOptionIds\":[]}," +
                "{\"FloorIndex\":0,\"RoomIndex\":1,\"RoomOptionId\":\"placement.option.room.basic\"," +
                "\"MonsterOptionIds\":[],\"TrapOptionIds\":[],\"LootNodeOptionIds\":[]}],\"NextRevision\":3}";
            Gd66DetachedSpatialMigrationTransactionTests.SemanticFixtureExecution run =
                Gd66DetachedSpatialMigrationTransactionTests.RunPopulatedSemanticFixture(
                    "writer-live-target-" + selectedRoom, 6, members);
            Assert.That(PhaseFourTestSupport.Upgrade(run.Attempt.Candidate.GetBytes(), run.Limits,
                out byte[] current), Is.True);
            var validated = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(current,
                PhaseFourTestSupport.CurrentContext(run.Compatibility, run.Production, run.LegacyBytes, run.Limits));
            Assert.That(validated.IsValid, Is.True, validated.Reason);
            var state = validated.State;
            var save = new SaveData { mvpSelectedRoomSlotIndex = selectedRoom,
                canonicalSpatialAuthority = state.Authority, spatialFloors = state.Floors,
                validatedCanonicalSpatialState = state };
            CanonicalMvpRouteProjectionResult projection =
                CanonicalMvpRouteProjection.InspectWithProductionContent(save, run.Production);

            string target = GameRoot.ResolveCanonicalMutationTargetRoomId(save,
                LegacyGameplayConfigurationContract.Parse(run.LegacyBytes), run.Production,
                projection.Rooms);

            Assert.That(target, Is.EqualTo(run.State.Floors[0].Layout.Rooms[selectedRoom].RoomInstanceId));
        }

        [Test]
        public void R2ReplacementCapacityIgnoresOtherRoomAssignments()
        {
            const string members = "\"mvpRoomSlotAssignments\":{\"Rooms\":[" +
                "{\"FloorIndex\":0,\"RoomIndex\":0,\"RoomOptionId\":\"placement.option.room.basic\"," +
                "\"MonsterOptionIds\":[],\"TrapOptionIds\":[],\"LootNodeOptionIds\":[]}," +
                "{\"FloorIndex\":0,\"RoomIndex\":1,\"RoomOptionId\":\"placement.option.room.basic\"," +
                "\"MonsterOptionIds\":[\"placement.option.monster.skeleton\"]," +
                "\"TrapOptionIds\":[],\"LootNodeOptionIds\":[]}],\"NextRevision\":3}";
            Gd66DetachedSpatialMigrationTransactionTests.SemanticFixtureExecution run =
                Gd66DetachedSpatialMigrationTransactionTests.RunPopulatedSemanticFixture(
                    "writer-r2-capacity", 6, members);
            Assert.That(PhaseFourTestSupport.Upgrade(run.Attempt.Candidate.GetBytes(), run.Limits,
                out byte[] currentBytes), Is.True);
            DetachedCompleteSaveValidationResult current =
                DetachedCompleteSaveContract.ParseValidateAndRoundTrip(currentBytes, run.CurrentContext);
            Assert.That(current.IsValid, Is.True, current.Reason);
            SavedSpatialFloor floor = current.State.Floors[0];
            string target = floor.Layout.Rooms[0].RoomInstanceId;
            string other = floor.Layout.Rooms[1].RoomInstanceId;
            RoomContentAssignment template = floor.RoomContents.Assignments.Single();
            floor.RoomContents.Assignments = new[] { template,
                Assignment(other, 1), Assignment(other, 2) };
            floor.RoomContents.NextSequence = 3;
            floor.Layout.Rooms[0].RoomDefinitionId = "spatial.room.large_chamber";
            RunSimulationConfig config = LegacyGameplayConfigurationContract.Parse(run.LegacyBytes);

            DetachedCanonicalMutationResult result = DetachedCanonicalSpatialMutation.Prepare(current.State,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId, target), run.Production,
                run.Compatibility, config, run.Limits);

            Assert.That(result.Reason,
                Is.Not.EqualTo(DetachedCanonicalSpatialMutation.CapacityReductionReason));
        }

        [Test]
        public void WrongRoomIdentityFailsWithoutMutation()
        {
            Fixture fixture = Create();
            DetachedCanonicalMutationResult placed = fixture.Prepare(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));
            byte[] before = CanonicalSpatialSaveSerializer.Serialize(placed.State,
                fixture.Profile.Canonical).Value;

            DetachedCanonicalMutationResult result = DetachedCanonicalSpatialMutation.Prepare(placed.State,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.SkeletonOptionId, "missing.room"), fixture.Production,
                fixture.Compatibility, fixture.Configuration, fixture.Profile.Canonical);

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(CanonicalSpatialSaveSerializer.Serialize(placed.State,
                fixture.Profile.Canonical).Value, Is.EqualTo(before));
        }

        [Test]
        public void ProductionCapacityIsIndependentOfLegacyCapacityConfig()
        {
            Fixture fixture = Create();
            DetachedCanonicalMutationResult result = fixture.Prepare(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));
            RoomSpatialInstance room = result.State.Floors[0].Layout.Rooms[0];
            fixture.Configuration.MvpRoomSlotCapacities = Array.Empty<MvpRoomSlotCapacityConfig>();

            Assert.That(CanonicalRoomCapacityResolver.TryResolve(fixture.Production,
                room.RoomDefinitionId, out MvpRoomSlotCapacity capacity, out string reason), Is.True, reason);
            Assert.That(capacity.MonsterCapacity, Is.GreaterThan(0));
            Assert.That(capacity.TrapCapacity, Is.GreaterThan(0));
            Assert.That(capacity.LootCapacity, Is.GreaterThan(0));
        }

        [Test]
        public void MissingProductionRoomFailsClosed()
        {
            Fixture fixture = Create();
            SpatialContentCatalog catalog = fixture.Production.Catalog;
            catalog.Rooms = (catalog.Rooms ?? Array.Empty<RoomSpatialDefinition>()).Where(value =>
                value?.RoomDefinitionId != "spatial.room.basic").ToArray();
            var missing = new ProductionSpatialContentSnapshot(fixture.Production.Manifest,
                catalog, fixture.Production.Languages);

            DetachedCanonicalMutationResult result = DetachedCanonicalSpatialMutation.Prepare(fixture.State,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId), missing, fixture.Compatibility,
                fixture.Configuration, fixture.Profile.Canonical);

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Reason, Is.EqualTo("gd66.starter_profile.invalid"));
        }

        [Test]
        public void NarrowHallAndOccupiedRemovalFailWithoutDetachedMutation()
        {
            Fixture fixture = Create();
            DetachedCanonicalMutationResult narrow = fixture.Prepare(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.NarrowHallOptionId));
            DetachedCanonicalMutationResult occupied = fixture.Prepare(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.SkeletonOptionId));
            string roomId = occupied.State.Floors[0].Layout.Rooms[0].RoomInstanceId;
            DetachedCanonicalMutationResult removed = DetachedCanonicalSpatialMutation.Prepare(occupied.State,
                DetachedCanonicalMutationRequest.RemoveRoom(roomId), fixture.Production,
                fixture.Compatibility, fixture.Configuration, fixture.Profile.Canonical);

            Assert.That(narrow.IsSuccess, Is.False);
            Assert.That(narrow.Reason, Is.EqualTo(DetachedCanonicalSpatialMutation.UnsupportedRoomReason));
            Assert.That(removed.IsSuccess, Is.False);
            Assert.That(removed.Reason, Is.EqualTo(
                DetachedCanonicalSpatialMutation.StructuralRemovalDeferredReason));
        }

        [Test]
        public void CapacityReducingBasicReplacementRejectsRetainedContents()
        {
            Fixture fixture = Create();
            DetachedCanonicalSpatialSaveState state = fixture.Prepare(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId)).State;
            SavedSpatialFloor floor = state.Floors[0];
            RoomSpatialInstance room = floor.Layout.Rooms[0];
            room.RoomDefinitionId = "spatial.room.large_chamber";
            floor.RoomContents.Assignments = new[]
            {
                Assignment(room.RoomInstanceId, 0), Assignment(room.RoomInstanceId, 1),
                Assignment(room.RoomInstanceId, 2)
            };
            floor.RoomContents.NextSequence = 3;

            DetachedCanonicalMutationResult result = DetachedCanonicalSpatialMutation.Prepare(state,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId), fixture.Production,
                fixture.Compatibility, fixture.Configuration, fixture.Profile.Canonical);

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Reason, Is.EqualTo(DetachedCanonicalSpatialMutation.CapacityReductionReason));
        }

        [Test]
        public void SuccessfulWritePersistsExactCompleteBytesThenPublishesRuntime()
        {
            Fixture fixture = CreateWithUnknownEvidence();
            long boundary = fixture.Runtime.lastSavedUtcUnix;
            fixture.Runtime.lastPausedUtcUnix = 777;
            fixture.Runtime.structureRuntime.ManaReserve = 123d;
            fixture.Runtime.mvpDungeonPlacements.Entries[0].OptionId =
                MvpDungeonPlacementIds.NarrowHallOptionId;

            DetachedCanonicalWriteResult result = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));

            Assert.That(result.IsSuccess, Is.True, result.Reason);
            Assert.That(result.ApplyExplicitRoomEffect, Is.True);
            Assert.That(result.GetPersistedBytes(), Is.EqualTo(fixture.FileSystem.ReadAllBytes(fixture.ActivePath)));
            Assert.That(result.Session.GetCurrentBytes(), Is.EqualTo(result.GetPersistedBytes()));
            string json = Encoding.UTF8.GetString(result.GetPersistedBytes());
            Assert.That(json, Does.Contain("\"unknownPrimary\":{\"n\":1.00}"));
            Assert.That(json, Does.Contain("\"unknownRoot\":[true,null]"));
            Assert.That(json, Does.Contain("\"mvpDungeonPlacements\":{\"Entries\":[{" +
                "\"CategoryId\":\"placement.category.room\"," +
                "\"OptionId\":\"placement.option.room.basic\""));
            Assert.That(json, Does.Not.Contain("\"OptionId\":\"placement.option.room.narrow_hall\""));
            Assert.That(result.RuntimeProjection.lastSavedUtcUnix, Is.EqualTo(boundary));
            Assert.That(result.RuntimeProjection.lastPausedUtcUnix, Is.EqualTo(777));
            Assert.That(result.RuntimeProjection.structureRuntime.ManaReserve, Is.EqualTo(123d));
            Assert.That(result.RuntimeProjection.validatedCanonicalSpatialState, Is.Not.Null);
            CanonicalMvpRouteProjectionResult route =
                CanonicalMvpRouteProjection.InspectWithProductionContent(
                    result.RuntimeProjection, fixture.Production);
            Assert.That(route.AuthorityState,
                Is.EqualTo(CanonicalMvpRuntimeAuthorityState.ValidatedCanonical));
            Assert.That(route.Rooms[0].Capacity.MonsterCapacity, Is.GreaterThan(0));
            Assert.That(fixture.FileSystem.Paths.Any(path =>
                path.Contains(".canonical-write-")), Is.False);
        }

        [Test]
        public void NativeCreationPersistsContextuallyValidatedCurrentSchemaWithLifecycleOwnership()
        {
            Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture source =
                Gd66DetachedSpatialMigrationTransactionTests.PrepareEmptyFixture(6, false);
            var profile = new SaveSpatialMigrationLimitsProfile(
                Gd66DetachedSpatialMigrationTransactionTests.RawLimitsForCoordinator,
                source.Limits, source.WholeLimits);
            var fileSystem = new Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem();
            string path = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "gd66-native-" +
                Guid.NewGuid().ToString("N") + ".json"));
            var recognized = new SaveData { contentVersion = "test", createdUtcUnix = 1,
                lastSavedUtcUnix = 1 };

            var inputs = PhaseFourTestSupport.CurrentContext(source.Compatibility, source.Production,
                source.LegacyBytes, source.Limits).RecoveryInputs;
            NativeCanonicalSaveResult result = NativeCanonicalSaveCreator.CreatePrecise(path, fileSystem,
                recognized, source.Production, profile,
                PhaseFourTestSupport.Acquisition(PhaseFourTestSupport.Economy(source.Production, source.Limits), source.Limits),
                inputs, new UnixTimePoint(1, 0));

            Assert.That(result.IsSuccess, Is.True, result.Reason);
            Assert.That(result.Validation.State.Authority.CreationKind,
                Is.EqualTo(CanonicalSpatialCreationKind.NativeCanonical));
            Assert.That(result.Validation.State.Authority.MigrationTransactionId, Is.Null.Or.Empty);
            Assert.That(result.Validation.State.Authority.MigrationDescriptorFingerprint, Is.Null.Or.Empty);
            Assert.That(result.Validation.State.Floors, Is.Empty);
            string json = Encoding.UTF8.GetString(fileSystem.ReadAllBytes(path));
            Assert.That(json, Does.Contain("\"schemaVersion\":" + CanonicalSaveSchemaVersions.TrapApparatusIntroduction));
            Assert.That(result.Validation.State.LifecycleAndOwnership, Is.Not.Null);
            Assert.That(result.Validation.State.LifecycleAndOwnership.Floors, Is.Empty);
            Assert.That(result.Validation.State.LifecycleAndOwnership.ReturnedContents, Is.Empty);
            Assert.That(json, Does.Not.Contain("\"mvpDungeonPlacements\""));
            Assert.That(json, Does.Not.Contain("\"mvpDungeonFloorLayout\""));
            Assert.That(json, Does.Not.Contain("\"mvpRoomSlotAssignments\""));
            Assert.That(result.Session.GetCurrentBytes(), Is.EqualTo(fileSystem.ReadAllBytes(path)));
        }

        [Test]
        public void CanonicalRouteDerivesImplicitAndExplicitRoomEffectsExactlyOnce()
        {
            Fixture fixture = Create();
            DetachedCanonicalMutationResult implicitState = fixture.Prepare(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.SkeletonOptionId));
            MvpOrderedRouteRoom implicitRoom = Route(implicitState.State, fixture).Single();
            MvpPlacementEffectsSummary implicitEffects = MvpPlacementEffectsResolver.ResolvePlacements(
                implicitRoom.ToOrderedPlacements(), fixture.Configuration);
            DetachedCanonicalMutationResult explicitState = DetachedCanonicalSpatialMutation.Prepare(
                implicitState.State, DetachedCanonicalMutationRequest.Place(
                    MvpDungeonPlacementIds.RoomCategoryId, MvpDungeonPlacementIds.BasicRoomOptionId,
                    implicitState.State.Floors[0].Layout.Rooms[0].RoomInstanceId), fixture.Production,
                fixture.Compatibility, fixture.Configuration, fixture.Profile.Canonical);
            MvpOrderedRouteRoom explicitRoom = Route(explicitState.State, fixture).Single();
            MvpPlacementEffectsSummary explicitEffects = MvpPlacementEffectsResolver.ResolvePlacements(
                explicitRoom.ToOrderedPlacements(), fixture.Configuration);

            Assert.That(implicitRoom.IncludeRoomPlacement, Is.False);
            Assert.That(implicitEffects.ContributingOptionIds.Count(value =>
                value == MvpDungeonPlacementIds.BasicRoomOptionId), Is.EqualTo(0));
            Assert.That(explicitRoom.IncludeRoomPlacement, Is.True);
            Assert.That(explicitEffects.ContributingOptionIds.Count(value =>
                value == MvpDungeonPlacementIds.BasicRoomOptionId), Is.EqualTo(1));
            Assert.That(explicitEffects.ContributingOptionIds.Count(value =>
                value == MvpDungeonPlacementIds.SkeletonOptionId), Is.EqualTo(1));
        }

        [Test]
        public void NoOpDoesNotWriteOrPublish()
        {
            Fixture fixture = Create();
            DetachedCanonicalMutationResult placed = fixture.Prepare(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));
            Fixture populated = fixture.Rebase(placed.State);
            byte[] before = populated.FileSystem.ReadAllBytes(populated.ActivePath);

            DetachedCanonicalWriteResult result = populated.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));

            Assert.That(result.IsNoOp, Is.True);
            Assert.That(result.Reason, Is.EqualTo(DetachedCanonicalSpatialMutation.NoOpReason));
            Assert.That(populated.FileSystem.ReadAllBytes(populated.ActivePath), Is.EqualTo(before));
            Assert.That(result.RuntimeProjection, Is.Null);
        }

        [Test]
        public void RecognizedStateOnlySaveKeepsCanonicalAndUnknownEvidence()
        {
            Fixture fixture = CreateWithUnknownEvidence();
            long boundary = fixture.Runtime.lastSavedUtcUnix;
            fixture.Runtime.lastPausedUtcUnix = 991;
            byte[] canonicalBefore = CanonicalSpatialSaveSerializer.Serialize(fixture.State,
                fixture.Profile.Canonical).Value;

            DetachedCanonicalWriteResult result = fixture.Authority.SaveRecognizedState(
                fixture.ActivePath, fixture.FileSystem, fixture.Session, fixture.Runtime);

            Assert.That(result.IsSuccess, Is.True, result.Reason);
            Assert.That(result.RuntimeProjection.lastSavedUtcUnix, Is.EqualTo(boundary));
            Assert.That(result.RuntimeProjection.lastPausedUtcUnix, Is.EqualTo(991));
            Assert.That(CanonicalSpatialSaveSerializer.Serialize(result.Validation.State,
                fixture.Profile.Canonical).Value, Is.EqualTo(canonicalBefore));
            string json = Encoding.UTF8.GetString(result.GetPersistedBytes());
            Assert.That(json, Does.Contain("\"unknownPrimary\":{\"n\":1.00}"));
            Assert.That(json, Does.Contain("\"unknownRoot\":[true,null]"));
        }

        [Test]
        public void RecognizedStateSavePersistsExplicitNullableClearsAndReopensThemAsNull()
        {
            Fixture fixture = Create();
            var pending = fixture.Context.RecoveryInputs.Bootstrap.researchPendingScaffold;
            var progress = fixture.Context.RecoveryInputs.Bootstrap.researchProgressScaffold;
            fixture.Runtime.researchPending = new ResearchPendingState
                { SlotId = pending.slotId, ProjectId = pending.projectId };
            fixture.Runtime.researchProgress = new ResearchProgressState
            {
                SlotId = pending.slotId, ProjectId = pending.projectId, ProgressUnits = 1d,
                RuleSourceIdUsed = progress.ruleSourceId
            };
            fixture.Runtime.lastOfflineSummary = new OfflineSummary
                { RuleResolved = true, RuleSourceIdUsed = "rule.old" };
            DetachedCanonicalWriteResult populated = fixture.Authority.SaveRecognizedState(
                fixture.ActivePath, fixture.FileSystem, fixture.Session, fixture.Runtime);
            fixture.Accept(populated);
            Assert.That(fixture.Runtime.researchPending.SlotId, Is.EqualTo(pending.slotId));
            Assert.That(fixture.Runtime.researchPending.ProjectId, Is.EqualTo(pending.projectId));
            Assert.That(fixture.Runtime.researchProgress.SlotId, Is.EqualTo(pending.slotId));
            Assert.That(fixture.Runtime.researchProgress.ProjectId, Is.EqualTo(pending.projectId));
            Assert.That(fixture.Runtime.researchProgress.ProgressUnits, Is.EqualTo(1d));
            Assert.That(fixture.Runtime.researchProgress.RuleSourceIdUsed, Is.EqualTo(progress.ruleSourceId));
            Assert.That(fixture.Runtime.lastOfflineSummary.RuleResolved, Is.True);
            Assert.That(fixture.Runtime.lastOfflineSummary.RuleSourceIdUsed, Is.EqualTo("rule.old"));
            fixture.Runtime.researchPending = null;
            fixture.Runtime.researchProgress = null;
            fixture.Runtime.lastOfflineSummary = null;

            DetachedCanonicalWriteResult cleared = fixture.Authority.SaveRecognizedState(
                fixture.ActivePath, fixture.FileSystem, fixture.Session, fixture.Runtime);

            Assert.That(cleared.IsSuccess, Is.True, cleared.Reason);
            Assert.That(cleared.GetPersistedBytes(), Is.EqualTo(
                fixture.FileSystem.ReadAllBytes(fixture.ActivePath)));
            string json = Encoding.UTF8.GetString(cleared.GetPersistedBytes());
            Assert.That(json, Does.Contain("\"researchPending\":null"));
            Assert.That(json, Does.Contain("\"researchProgress\":null"));
            Assert.That(json, Does.Contain("\"lastOfflineSummary\":null"));
            Assert.That(json, Does.Not.Contain("research.old"));
            Assert.That(json, Does.Not.Contain("rule.old"));
            Assert.That(cleared.RuntimeProjection.researchPending, Is.Null);
            Assert.That(cleared.RuntimeProjection.researchProgress, Is.Null);
            Assert.That(cleared.RuntimeProjection.lastOfflineSummary, Is.Null);
            DetachedCanonicalSaveSessionResult reopened = DetachedCanonicalSaveSession.Open(
                cleared.GetPersistedBytes(), fixture.Context, fixture.Profile);
            Assert.That(reopened.IsSuccess, Is.True, reopened.Reason);
            DetachedCompleteSaveValidationResult revalidated =
                DetachedCompleteSaveContract.ParseValidateAndRoundTrip(
                    reopened.Session.GetCurrentBytes(), fixture.Context);
            Assert.That(CanonicalMvpRouteProjection.TryPublishValidated(revalidated,
                fixture.Production, out SaveData republished, out string publishReason),
                Is.True, publishReason);
            Assert.That(republished.researchPending, Is.Null);
            Assert.That(republished.researchProgress, Is.Null);
            Assert.That(republished.lastOfflineSummary, Is.Null);
        }

        [Test]
        public void RecognizedOnlySaveMissingProductionFailsBeforeFilesystemMutation()
        {
            Fixture fixture = Create();
            var authority = new DetachedCanonicalWriteAuthority(null, fixture.Compatibility,
                fixture.Configuration, fixture.Context, fixture.Profile);

            DetachedCanonicalWriteResult result = authority.SaveRecognizedState(fixture.ActivePath,
                fixture.FileSystem, fixture.Session, fixture.Runtime);

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(fixture.FileSystem.Operations, Is.Empty);
        }

        [Test]
        public void StaleSuppliedStateCannotOverrideSessionAuthority()
        {
            Fixture fixture = Create();
            DetachedCanonicalMutationResult stale = fixture.Prepare(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));
            byte[] before = fixture.FileSystem.ReadAllBytes(fixture.ActivePath);

            DetachedCanonicalWriteResult result = fixture.Authority.Execute(fixture.ActivePath,
                fixture.FileSystem, fixture.Session, stale.State, fixture.Runtime,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.SkeletonOptionId));

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(fixture.FileSystem.ReadAllBytes(fixture.ActivePath), Is.EqualTo(before));
        }

        [Test]
        public void ProductionInspectionRejectsReplacedCanonicalReferences()
        {
            Fixture fixture = Create();
            fixture.Runtime.spatialFloors = Array.Empty<SavedSpatialFloor>();

            CanonicalMvpRouteProjectionResult result =
                CanonicalMvpRouteProjection.InspectWithProductionContent(
                    fixture.Runtime, fixture.Production);

            Assert.That(result.AuthorityState,
                Is.EqualTo(CanonicalMvpRuntimeAuthorityState.ContradictoryCanonical));
        }

        [TestCase("rollback")]
        [TestCase("candidate")]
        public void PartialPriorEvidenceWithValidatedActiveIsRetiredAndRetrySucceeds(string kind)
        {
            Fixture fixture = Create();
            string evidence = EvidencePath(fixture, 'a', 'b', kind);
            fixture.FileSystem.Seed(evidence, new byte[] { 1, 2, 3 });

            DetachedCanonicalWriteResult result = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));

            Assert.That(result.IsSuccess, Is.True, result.Reason);
            Assert.That(fixture.FileSystem.Exists(evidence), Is.False);
            Assert.That(fixture.FileSystem.Paths.Count(path =>
                path.Contains(".canonical-write-")), Is.EqualTo(0));
        }

        [Test]
        public void ObsoleteOwnedEvidenceIsDeletedWithoutReadingItsPayload()
        {
            Fixture fixture = Create();
            string evidence = EvidencePath(fixture, 'a', 'b', "rollback");
            fixture.FileSystem.Seed(evidence, new byte[] { 1, 2, 3 });
            fixture.FileSystem.EnableTargetedFailure(
                Gd66DetachedSpatialMigrationTransactionTests.OperationType.Read,
                paths => paths.Length == 1 && paths[0] == evidence, 1, false);

            DetachedCanonicalWriteResult result = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));

            Assert.That(result.IsSuccess, Is.True, result.Reason);
            Assert.That(fixture.FileSystem.Operations.Any(operation =>
                operation.Type == Gd66DetachedSpatialMigrationTransactionTests.OperationType.Read &&
                operation.Paths.Length == 1 && operation.Paths[0] == evidence), Is.False);
            Assert.That(fixture.FileSystem.Exists(evidence), Is.False);
        }

        [Test]
        public void RollbackDeleteFailureAfterCandidateProofReturnsCandidateSuccessAndNextSaveSettlesEvidence()
        {
            Fixture fixture = Create();
            fixture.FileSystem.EnableTargetedFailure(
                Gd66DetachedSpatialMigrationTransactionTests.OperationType.Delete,
                paths => paths.Length == 1 && paths[0].EndsWith(".rollback", StringComparison.Ordinal),
                1, false);

            DetachedCanonicalWriteResult first = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));

            AssertCandidateSuccess(fixture, first);
            Assert.That(first.RuntimeProjection.validatedCanonicalSpatialState,
                Is.Not.SameAs(fixture.Runtime.validatedCanonicalSpatialState));
            Assert.That(fixture.FileSystem.Paths.Count(path => path.EndsWith(
                ".rollback", StringComparison.Ordinal)), Is.EqualTo(1));

            fixture.FileSystem.DisableFailure();
            fixture.Accept(first);
            fixture.Runtime.lastPausedUtcUnix++;
            DetachedCanonicalWriteResult second = fixture.Authority.SaveRecognizedState(
                fixture.ActivePath, fixture.FileSystem, fixture.Session, fixture.Runtime);

            AssertCandidateSuccess(fixture, second);
            Assert.That(fixture.FileSystem.Paths.Count(path =>
                path.Contains(".canonical-write-")), Is.EqualTo(0));
        }

        [Test]
        public void CleanupFlushFailureAfterCandidateProofReturnsCandidateSuccess()
        {
            Fixture fixture = Create();
            fixture.FileSystem.EnableFailure(
                Gd66DetachedSpatialMigrationTransactionTests.OperationType.Flush, 2);

            DetachedCanonicalWriteResult result = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));

            AssertCandidateSuccess(fixture, result);
            Assert.That(fixture.FileSystem.Paths.Count(path =>
                path.Contains(".canonical-write-")), Is.EqualTo(0));
        }

        [Test]
        public void PartialDurableRollbackWriteIsSettledOnRetry()
        {
            Fixture fixture = Create();
            fixture.FileSystem.EnablePartialWriteFailure(3);
            DetachedCanonicalWriteResult interrupted = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));

            DetachedCanonicalWriteResult retry = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));

            Assert.That(interrupted.IsSuccess, Is.False);
            Assert.That(retry.IsSuccess, Is.True, retry.Reason);
            Assert.That(fixture.FileSystem.Paths.Count(path =>
                path.Contains(".canonical-write-")), Is.EqualTo(0));
        }

        [Test]
        public void PriorTransitionEvidenceIsSettledBeforeDifferentNextTransition()
        {
            Fixture fixture = Create();
            string oldRollback = EvidencePath(fixture, '1', '2', "rollback");
            fixture.FileSystem.Seed(oldRollback, fixture.FileSystem.ReadAllBytes(fixture.ActivePath));

            DetachedCanonicalWriteResult result = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                    MvpDungeonPlacementIds.SkeletonOptionId));

            Assert.That(result.IsSuccess, Is.True, result.Reason);
            Assert.That(fixture.FileSystem.Exists(oldRollback), Is.False);
            Assert.That(fixture.FileSystem.Paths.Count(path =>
                path.Contains(".canonical-write-")), Is.EqualTo(0));
        }

        [Test]
        public void PrototypeRemovalIsRejectedWithoutWriteOrPublication()
        {
            Fixture fixture = Create();
            DetachedCanonicalWriteResult first = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));
            fixture.Accept(first);
            string roomId = fixture.State.Floors[0].Layout.Rooms[0].RoomInstanceId;
            byte[] before = fixture.FileSystem.ReadAllBytes(fixture.ActivePath);
            DetachedCanonicalWriteResult second = fixture.Execute(
                DetachedCanonicalMutationRequest.RemoveRoom(roomId));

            Assert.That(first.IsSuccess, Is.True, first.Reason);
            Assert.That(second.IsSuccess, Is.False);
            Assert.That(second.Reason, Is.EqualTo(
                DetachedCanonicalSpatialMutation.StructuralRemovalDeferredReason));
            Assert.That(second.RuntimeProjection, Is.Null);
            Assert.That(second.Session, Is.Null);
            CollectionAssert.AreEqual(before, fixture.FileSystem.ReadAllBytes(fixture.ActivePath));
            Assert.That(fixture.FileSystem.Paths.Count(path =>
                path.Contains(".canonical-write-")), Is.EqualTo(0));
        }

        [Test]
        public void EvidenceEnumerationIsBoundedAndFailsRecoveryRequired()
        {
            Fixture fixture = Create();
            int maximum = fixture.Profile.Canonical.Serialized.MaximumCollectionRecords;
            for (int index = 0; index <= maximum; index++)
            {
                string first = index.ToString("x16", CultureInfo.InvariantCulture);
                string name = Path.GetFileName(fixture.ActivePath) + ".canonical-write-" + first +
                    "-0000000000000000.rollback";
                fixture.FileSystem.Seed(Path.Combine(Path.GetDirectoryName(fixture.ActivePath), name),
                    new byte[] { 1 });
            }

            DetachedCanonicalWriteResult result = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));

            Assert.That(result.Reason,
                Is.EqualTo(DetachedCanonicalWriteAuthority.RecoveryRequiredReason));
        }

        [Test]
        public void FailedStagingWriteLeavesDiskAndRuntimeUnpublished()
        {
            Fixture fixture = Create();
            byte[] before = fixture.FileSystem.ReadAllBytes(fixture.ActivePath);
            fixture.FileSystem.EnableFailure(
                Gd66DetachedSpatialMigrationTransactionTests.OperationType.Write, 2);

            DetachedCanonicalWriteResult result = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Reason, Is.EqualTo(DetachedCanonicalWriteAuthority.AtomicSaveFailedReason));
            Assert.That(fixture.FileSystem.ReadAllBytes(fixture.ActivePath), Is.EqualTo(before));
            Assert.That(result.RuntimeProjection, Is.Null);
            Assert.That(result.Session, Is.Null);
        }

        [TestCase(Gd66DetachedSpatialMigrationTransactionTests.OperationType.Replace, 1)]
        [TestCase(Gd66DetachedSpatialMigrationTransactionTests.OperationType.Flush, 1)]
        public void FailedReplaceOrDurabilityRestoresOldDiskAndPublishesNothing(
            Gd66DetachedSpatialMigrationTransactionTests.OperationType operation, int occurrence)
        {
            Fixture fixture = Create();
            byte[] before = fixture.FileSystem.ReadAllBytes(fixture.ActivePath);
            fixture.FileSystem.EnableFailure(operation, occurrence);

            DetachedCanonicalWriteResult result = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Reason, Is.EqualTo(DetachedCanonicalWriteAuthority.AtomicSaveFailedReason));
            Assert.That(fixture.FileSystem.ReadAllBytes(fixture.ActivePath), Is.EqualTo(before));
            Assert.That(result.RuntimeProjection, Is.Null);
            Assert.That(result.Session, Is.Null);
        }

        [Test]
        public void RestoreFailureReturnsRecoveryRequiredNotOrdinaryAtomicFailure()
        {
            Fixture fixture = Create();
            fixture.FileSystem.EnableFailureSequence(
                Gd66DetachedSpatialMigrationTransactionTests.OperationType.Flush, 1,
                Gd66DetachedSpatialMigrationTransactionTests.OperationType.Replace, 2);

            DetachedCanonicalWriteResult result = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Reason,
                Is.EqualTo(DetachedCanonicalWriteAuthority.RecoveryRequiredReason));
            Assert.That(result.Reason,
                Is.Not.EqualTo(DetachedCanonicalWriteAuthority.AtomicSaveFailedReason));
            Assert.That(result.RuntimeProjection, Is.Null);
        }

        private static Fixture Create() => Fixture.Create(null);
        private static Fixture CreateR1()
        {
            Fixture fixture = Create();
            DetachedCanonicalWriteResult room = fixture.Execute(
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                    MvpDungeonPlacementIds.BasicRoomOptionId));
            fixture.Accept(room);
            return fixture;
        }

        private static Fixture CreateR2ForDeletion(int targetY, string terminalPoint = "north")
        {
            Fixture fixture = CreateR1();
            DetachedCanonicalWriteResult construction = fixture.Execute(
                DetachedCanonicalMutationRequest.Construct(Preview(fixture, 0, targetY, terminalPoint)));
            fixture.Accept(construction); return fixture;
        }

        private static StructuralEditPreview DeletionPreview(Fixture fixture) =>
            StructuralDeletionService.Preview(fixture.State, new StructuralDeletionRequest
                { TargetRoomInstanceId = "compat.floor.00.room.player.0000" }, fixture.RemovalPolicy,
                fixture.Production, fixture.Configuration, fixture.Profile.Canonical);

        private static StructuralEditPreview Preview(Fixture fixture, int x, int y,
            string terminalPoint)
        {
            StructuralEditPreview preview = StructuralEditService.Preview(fixture.State,
                new StructuralConstructionRequest
                {
                    RoomDefinitionId = "spatial.room.basic",
                    Anchor = new TileCoordinate(x, y),
                    Orientation = CardinalOrientation.Zero,
                    TerminalConnectionPointId = terminalPoint
                }, fixture.Production, fixture.Compatibility, fixture.Configuration,
                fixture.Profile.Canonical);
            Assert.That(preview.IsValid, Is.True, string.Join(",", preview.ReasonCodes));
            return preview;
        }
        private static Fixture CreateWithUnknownEvidence() => Fixture.Create(
            "\"mvpDungeonPlacements\":{\"Entries\":[{\"CategoryId\":\"placement.category.room\"," +
            "\"OptionId\":\"placement.option.room.basic\",\"Revision\":1}],\"NextRevision\":2}," +
            "\"unknownPrimary\":{\"n\":1.00}", "\"unknownRoot\":[true,null]");

        private static RoomContentAssignment Assignment(string roomId, long sequence) =>
            new RoomContentAssignment { AssignmentId = roomId + ".content.monster." +
                sequence.ToString("D4", CultureInfo.InvariantCulture), RoomInstanceId = roomId,
                CategoryId = MvpDungeonPlacementIds.MonsterCategoryId,
                OptionId = MvpDungeonPlacementIds.SkeletonOptionId, Sequence = sequence };

        private static string EvidencePath(Fixture fixture, char first, char second, string kind) =>
            Path.Combine(Path.GetDirectoryName(fixture.ActivePath), Path.GetFileName(fixture.ActivePath) +
                ".canonical-write-" + new string(first, 16) + "-" + new string(second, 16) + "." + kind);

        private static void AssertCandidateSuccess(Fixture fixture,
            DetachedCanonicalWriteResult result)
        {
            Assert.That(result.IsSuccess, Is.True, result.Reason);
            Assert.That(result.Session, Is.Not.Null);
            Assert.That(result.RuntimeProjection, Is.Not.Null);
            Assert.That(result.RuntimeProjection.validatedCanonicalSpatialState,
                Is.SameAs(result.Validation.State));
            Assert.That(result.GetPersistedBytes(),
                Is.EqualTo(fixture.FileSystem.ReadAllBytes(fixture.ActivePath)));
            Assert.That(result.Session.GetCurrentBytes(), Is.EqualTo(result.GetPersistedBytes()));
        }

        private static MvpOrderedRouteRoom[] Route(DetachedCanonicalSpatialSaveState state, Fixture fixture)
        {
            var save = new SaveData { canonicalSpatialAuthority = state.Authority,
                spatialFloors = state.Floors, validatedCanonicalSpatialState = state };
            return CanonicalMvpRouteProjection.InspectWithProductionContent(save,
                fixture.Production).Rooms;
        }

        internal sealed class Fixture
        {
            internal ProductionSpatialContentSnapshot Production;
            internal SpatialLayoutCompatibilitySnapshot Compatibility;
            internal RunSimulationConfig Configuration;
            internal SaveSpatialMigrationLimitsProfile Profile;
            internal DetachedCurrentTargetValidationContext Context;
            internal DetachedCanonicalSaveSession Session;
            internal DetachedCanonicalSpatialSaveState State;
            internal StructuralContentRemovalPolicySnapshot RemovalPolicy;
            internal DungeonBuilder.M0.Economy.StructuralEconomySnapshot Economy;
            internal DungeonBuilder.M0.Economy.ContentAcquisitionEconomySnapshot Acquisition;
            internal BasicBranchingResearchSnapshot BranchingResearch;
            internal RoomContentSpatialOccupancySnapshot Occupancy;
            internal RoomContentPositionMigrationProfilesSnapshot PositionProfiles;
            internal SaveData Runtime;
            internal Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem FileSystem;
            internal string ActivePath;
            internal byte[] FrozenSixteen;
            internal DetachedCanonicalWriteAuthority Authority => new DetachedCanonicalWriteAuthority(
                Production, Compatibility, Configuration, Context, Profile, RemovalPolicy, Economy,
                acquisition: Acquisition, branchingResearch: BranchingResearch);

            internal static Fixture Create(string primaryUnknown, string rootUnknown = null,
                SaveSpatialMigrationLimitsProfile workloadProfile = null, byte[][] recoveryInputBytes = null,
                bool productionTrapRules = false)
            {
                string primary = primaryUnknown == null ? string.Empty : primaryUnknown;
                string root = rootUnknown == null ? string.Empty : "," + rootUnknown;
                byte[] original = Encoding.UTF8.GetBytes("{\"schema\":\"save_root\",\"schemaVersion\":6," +
                    "\"primary\":{" + primary + "}" + root + "}");
                Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture source =
                    Gd66DetachedSpatialMigrationTransactionTests.PrepareEmptyFixture(6, false, original,
                        workloadProfile?.Raw, workloadProfile?.Whole, workloadProfile?.Canonical);
                Assert.That(source.Result.IsSuccess, Is.True, source.Result.Reason);
                byte[] candidate = source.Result.Attempt.Candidate.GetBytes();
                Assert.That(PhaseFourTestSupport.UpgradeFrozenSixteen(candidate, source.Limits,
                    out var frozenSixteen), Is.True);
                // Explicit fresh test authorship, never production migration or
                // rebinding of an admitted run. Immutable consumed bytes precede
                // creation of the synthetic current-schema owner.
                const string assets = "Assets/_Project/Resources/";
                byte[] Resource(string name) => productionTrapRules ? File.ReadAllBytes(assets + name + ".json") : null;
                var inputs = new RecoveryRuntimeInputs(recoveryInputBytes ?? H1F4RecoveryContractTests.Inputs(), source.Production,
                    ProductionSpatialContentWorkloadLimitParser.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(
                        "Assets/_Project/Data/Production/DungeonSpatial/validation_limits.json")).Limits, source.Limits,
                    researchRules: productionTrapRules ? Directory.GetFiles(assets + "ResearchTiming", "*.json").Select(File.ReadAllBytes) : null,
                    researchProjects: Resource("research_projects"), activeMana: Resource("active_mana"),
                    trapRestoration: Resource("trap_restoration"));
                candidate = PhaseFourTestSupport.SyntheticCurrent(frozenSixteen, source.Limits, inputs.Identity);
                RoomContentSpatialOccupancySnapshot occupancy = inputs.Occupancy;
                RoomContentPositionMigrationProfilesSnapshot positionProfiles =
                    PhaseFourTestSupport.PositionProfiles(source.Limits);
                var context = new DetachedCurrentTargetValidationContext(inputs.Compatibility,
                    source.Production, LegacyGameplayConfigurationContract.SerializeCanonical(inputs.Configuration),
                    source.Limits, occupancy, monsterRecovery: inputs.Monsters);
                context.BindRecoveryInputs(inputs);
                var profile = workloadProfile ?? new SaveSpatialMigrationLimitsProfile(
                    Gd66DetachedSpatialMigrationTransactionTests.RawLimitsForCoordinator,
                    source.Limits, source.WholeLimits);
                DetachedCompleteSaveValidationResult validation =
                    DetachedCompleteSaveContract.ParseValidateAndRoundTrip(candidate, context);
                Assert.That(validation.IsValid, Is.True, validation.Reason);
                DetachedCanonicalSaveSessionResult opened =
                    DetachedCanonicalSaveSession.Open(candidate, context, profile);
                Assert.That(opened.IsSuccess, Is.True, opened.Reason);
                if (primaryUnknown != null && primaryUnknown.Contains("mvpDungeonPlacements"))
                {
                    var empty = new DetachedCanonicalSpatialSaveState
                    { Authority = validation.State.Authority, Floors = Array.Empty<SavedSpatialFloor>(),
                      LifecycleAndOwnership = NativeStructuralIdentity.CreateInitialLifecycle(
                          Array.Empty<SavedSpatialFloor>()) };
                    DetachedCanonicalSaveSessionResult emptied =
                        opened.Session.PrepareSpatialOnlyReplacement(empty, StructuralInvestment.Zero(empty));
                    candidate = emptied.Update.GetBytes();
                    validation = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(candidate, context);
                    opened = DetachedCanonicalSaveSession.Open(candidate, context, profile);
                }
                CanonicalMvpRouteProjection.TryPublishValidated(validation, source.Production,
                    out SaveData runtime, out string reason);
                runtime.structureRuntime.ManaReserve = 1000; // Test-funded Phase 3 regression fixture.
                var fs = new Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem();
                string path = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "gd66-canonical-write-" +
                    Guid.NewGuid().ToString("N") + ".json"));
                fs.Seed(path, candidate);
                Assert.That(StructuralContentRemovalPolicyAuthority.TryParse(File.ReadAllBytes(
                    StructuralContentRemovalPolicyAuthority.ProductionPath), out var removalPolicy), Is.True);
                Assert.That(BasicBranchingResearchAuthority.TryParse(
                    AssetDatabase.LoadAssetAtPath<TextAsset>(
                        "Assets/_Project/Data/Production/Research/Dungeon_Builder_Research_Export_Bundle/architecture/research_nodes.json"),
                    AssetDatabase.LoadAssetAtPath<TextAsset>(
                        "Assets/_Project/Data/Production/Research/Dungeon_Builder_Research_Export_Bundle/architecture/tables.json"),
                    out var branchingResearch), Is.True);
                return new Fixture { Production = source.Production, Compatibility = inputs.Compatibility,
                    Configuration = context.RecoveryInputs.Configuration,
                    Profile = profile, Context = context, Session = opened.Session, State = validation.State,
                    Runtime = runtime, FileSystem = fs, ActivePath = path, RemovalPolicy = removalPolicy,
                    Economy = context.RecoveryInputs.Economy,
                    Acquisition = PhaseFourTestSupport.Acquisition(PhaseFourTestSupport.Economy(source.Production, source.Limits), source.Limits),
                    BranchingResearch = branchingResearch, Occupancy = occupancy,
                    PositionProfiles = positionProfiles, FrozenSixteen = frozenSixteen };
            }

            internal DetachedCanonicalMutationResult Prepare(DetachedCanonicalMutationRequest request) =>
                DetachedCanonicalSpatialMutation.Prepare(State, request, Production, Compatibility,
                    Configuration, Profile.Canonical, null, null, null, null, null, Occupancy);

            internal DetachedCanonicalWriteResult Execute(DetachedCanonicalMutationRequest request) =>
                Authority.Execute(ActivePath, FileSystem, Session, State, Runtime, request);

            internal void Accept(DetachedCanonicalWriteResult result)
            {
                Assert.That(result.IsSuccess, Is.True, result.Reason);
                Session = result.Session; State = result.Validation.State;
                Runtime = result.RuntimeProjection;
            }

            internal void Reopen()
            {
                byte[] bytes = FileSystem.ReadAllBytes(ActivePath);
                DetachedCanonicalSaveSessionResult opened = DetachedCanonicalSaveSession.Open(bytes, Context, Profile);
                Assert.That(opened.IsSuccess, Is.True, opened.Reason);
                DetachedCompleteSaveValidationResult validated = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(bytes, Context);
                Assert.That(validated.IsValid, Is.True, validated.Reason);
                Assert.That(CanonicalMvpRouteProjection.TryPublishValidated(validated, Production,
                    out SaveData runtime, out string reason), Is.True, reason);
                Session = opened.Session; State = validated.State; Runtime = runtime;
                CollectionAssert.AreEqual(bytes, Session.GetCurrentBytes());
            }

            internal void ReopenWithSupportedForegroundProfiles()
            {
                var inputs = Context.RecoveryInputs;
                Assert.That(BootstrapConfigValidationService.TryParseRunSimulationConfig(
                    Encoding.UTF8.GetString(inputs.Identity.GetInput(0)), out var original), Is.True);
                Assert.That(JsonUtility.ToJson(Configuration), Is.EqualTo(JsonUtility.ToJson(original)),
                    "Author test configuration before creating its owner; do not change consumed inputs afterward");
                Assert.That(JsonUtility.ToJson(Configuration.CombatC0), Is.EqualTo(JsonUtility.ToJson(original.CombatC0)));
                Profile = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile;
                Context = new DetachedCurrentTargetValidationContext(inputs.Compatibility, Production,
                    LegacyGameplayConfigurationContract.SerializeCanonical(inputs.Configuration), Profile.Canonical, inputs.Occupancy,
                    livingDungeonProfiles: new[] { inputs.OneFloor.CreateProfile(Profile.Canonical.ForSchema(13).Serialized),
                        inputs.TwoFloor.CreateProfile(Profile.Canonical.ForSchema(13).Serialized) }, monsterRecovery: inputs.Monsters);
                Context.BindRecoveryInputs(inputs);
                Reopen();
            }

            internal Fixture Rebase(DetachedCanonicalSpatialSaveState state)
            {
                DetachedRecognizedSaveStateSnapshotResult snapshot =
                    DetachedRecognizedSaveStateSnapshot.Capture(Runtime, Profile);
                DetachedCanonicalSaveSessionResult update = Session.PrepareLiveReplacement(snapshot, state,
                    StructuralInvestment.Zero(state)); // Test-only synthetic spatial fixture, no paid transaction.
                byte[] bytes = update.Update.GetBytes();
                DetachedCanonicalSaveSessionResult opened = DetachedCanonicalSaveSession.Open(bytes, Context, Profile);
                DetachedCompleteSaveValidationResult validation =
                    DetachedCompleteSaveContract.ParseValidateAndRoundTrip(bytes, Context);
                CanonicalMvpRouteProjection.TryPublishValidated(validation, Production,
                    out SaveData runtime, out string ignored);
                var fs = new Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem();
                string path = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "gd66-rebase-" +
                    Guid.NewGuid().ToString("N") + ".json"));
                fs.Seed(path, bytes);
                return new Fixture { Production = Production, Compatibility = Compatibility,
                    Configuration = Configuration, Profile = Profile, Context = Context,
                    Session = opened.Session, State = validation.State, Runtime = runtime,
                    FileSystem = fs, ActivePath = path, Economy = Economy, RemovalPolicy = RemovalPolicy,
                    Acquisition = Acquisition, Occupancy = Occupancy,
                    PositionProfiles = PositionProfiles, BranchingResearch = BranchingResearch };
            }
        }
    }
}
#endif
