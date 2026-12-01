#if UNITY_EDITOR
using System;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using DungeonBuilder.M0.Gameplay.Structures;
using NUnit.Framework;
using UnityEngine;
using Operation = DungeonBuilder.M0.Tests.EditMode.Gd66DetachedSpatialMigrationTransactionTests.OperationType;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public class PhaseFiveADurableBranchTests
    {
        [Test]
        public void SchemaNineUpgradesOnceToTenWithEmptyOwnersAndFrozenBytesOtherwisePreserved()
        {
            var fixture = DetachedCanonicalWriteAuthorityTests.Fixture.Create(null);
            string ten = PhaseFourTestSupport.FrozenTen(fixture.Session.GetCurrentBytes());
            int owners = ten.IndexOf(",\"corridorContent\":", StringComparison.Ordinal);
            string nineText = ten.Remove(owners, ten.Length - 2 - owners)
                .Replace("\"schemaVersion\":10", "\"schemaVersion\":9");
            byte[] nine = Encoding.UTF8.GetBytes(nineText);
            Assert.That(DetachedCompleteSaveContract.ParseValidateFrozenSchemaNineAndRoundTrip(
                nine, fixture.Profile.Canonical).IsValid, Is.True);
            Assert.That(SchemaNineToTenUpgrade.TryPrepare(nine, fixture.Profile.Canonical,
                out byte[] upgraded), Is.True);
            string current = Encoding.UTF8.GetString(upgraded);
            Assert.That(current, Does.Contain("\"schemaVersion\":10"));
            Assert.That(current, Does.Contain("\"corridorContent\":{\"Assignments\":[]}"));
            Assert.That(current, Does.Contain("\"sharedBranchKnowledge\":{\"Records\":[]}"));
            Assert.That(current.Replace("\"schemaVersion\":10", "\"schemaVersion\":9")
                .Replace(",\"corridorContent\":{\"Assignments\":[]},\"sharedBranchKnowledge\":{\"Records\":[]}", ""),
                Is.EqualTo(nineText));
            Assert.That(SchemaNineToTenUpgrade.TryPrepare(upgraded, fixture.Profile.Canonical, out _), Is.False);
        }

        [Test]
        public void FrozenSchemasRejectDeadEndWhileSchemaTenAcceptsItAndMigrationCannotSmuggleIt()
        {
            var fixture = BranchFixture(2, out OptionalBranchEditPreview preview);
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.ConstructBranch(preview)));
            byte[] ten = Encoding.UTF8.GetBytes(PhaseFourTestSupport.FrozenTen(fixture.Session.GetCurrentBytes()));
            Assert.That(DetachedCompleteSaveContract.ParseValidateFrozenSchemaTenAndRoundTrip(ten,
                fixture.Profile.Canonical).IsValid, Is.True);
            Assert.That(Encoding.UTF8.GetString(ten), Does.Contain("\"Kind\":6"));

            byte[] nine = FrozenSchemaWithDeadEnd(ten, 9);
            byte[] eight = FrozenSchemaWithDeadEnd(ten, 8);
            byte[] seven = FrozenSchemaWithDeadEnd(ten, 7);
            Assert.That(DetachedCompleteSaveContract.ParseValidateFrozenSchemaNineAndRoundTrip(
                nine, fixture.Profile.Canonical).IsValid, Is.False);
            Assert.That(DetachedCompleteSaveContract.ParseValidateFrozenSchemaEightAndRoundTrip(
                eight, fixture.Profile.Canonical).IsValid, Is.False);
            Assert.That(DetachedCompleteSaveContract.ParseValidateFrozenSchemaSevenAndRoundTrip(
                seven, fixture.Profile.Canonical).IsValid, Is.False);
            Assert.That(SchemaNineToTenUpgrade.TryPrepare(nine, fixture.Profile.Canonical, out _), Is.False);
            Assert.That(SchemaEightToNineUpgrade.TryPrepare(eight, fixture.Profile.Canonical, out _), Is.False);
            Assert.That(SchemaSevenToEightUpgrade.TryPrepare(seven, fixture.Profile.Canonical, out _), Is.False);
        }

        [Test]
        public void ResearchGateUsesAc300EffectAndFloorBound()
        {
            var fixture = DetachedCanonicalWriteAuthorityTests.Fixture.Create(null);
            FloorSpatialConfiguration floor = fixture.Production.Catalog.Floors.Single(value => value.FloorIndex == 0);
            BasicBranchingAllowanceResult locked = BasicBranchingResearchAuthority.Resolve(
                new CompletedResearchState(), fixture.BranchingResearch, floor);
            Assert.That(locked.IsResolved, Is.True);
            Assert.That(locked.EffectiveAllowance, Is.Zero);
            Assert.That(locked.Reason, Is.EqualTo(BasicBranchingResearchAuthority.ResearchRequiredReason));
            var completed = new CompletedResearchState { ProjectIds = new[] { BasicBranchingResearchAuthority.ResearchId } };
            BasicBranchingAllowanceResult allowed = BasicBranchingResearchAuthority.Resolve(
                completed, fixture.BranchingResearch, floor);
            Assert.That(allowed.IsResolved, Is.True);
            Assert.That(allowed.EffectiveAllowance, Is.EqualTo(Math.Min(
                fixture.BranchingResearch.AllowanceContribution, floor.OptionalBranchAllowance)));
            Assert.That(BasicBranchingResearchAuthority.Resolve(completed, null, floor).IsResolved, Is.False);
        }

        [Test]
        public void BranchConstructionEconomyPreviewCoversAffordabilityAndDoesNotMutateState()
        {
            var fixture = BranchFixture(2, out OptionalBranchEditPreview spatial);
            string before = JsonUtility.ToJson(fixture.State);
            double wallet = fixture.Runtime.structureRuntime.ManaReserve;
            StructuralInvestmentRecord[] investment = Current(fixture).Investment;
            Assert.That(fixture.Economy.TryCorridor(OptionalBranchStructuralEditService.CorridorDefinitionId,
                out double perTile), Is.True);
            double expected = perTile * spatial.OccupiedTiles.Length;

            StructuralEconomyPreview affordable = StructuralEconomyService.Preview(spatial,
                fixture.State, investment, expected + 1d, fixture.Economy);
            Assert.That(affordable.BaseCost, Is.EqualTo(expected));
            Assert.That(affordable.Cost, Is.EqualTo(expected));
            Assert.That(affordable.CurrentMana, Is.EqualTo(expected + 1d));
            Assert.That(affordable.ResultingMana, Is.EqualTo(1d));
            Assert.That(affordable.IsAffordable, Is.True);

            StructuralEconomyPreview exact = StructuralEconomyService.Preview(spatial,
                fixture.State, investment, expected, fixture.Economy);
            Assert.That(exact.IsAffordable, Is.True);
            Assert.That(exact.ResultingMana, Is.Zero);

            StructuralEconomyPreview insufficient = StructuralEconomyService.Preview(spatial,
                fixture.State, investment, expected - 1d, fixture.Economy);
            spatial.Economy = insufficient;
            Assert.That(insufficient.IsAffordable, Is.False);
            Assert.That(insufficient.Reason, Is.EqualTo(StructuralEconomyService.InsufficientReason));
            Assert.That(spatial.IsSpatiallyValid, Is.True);
            Assert.That(spatial.IsCommittable, Is.False);
            Assert.That(JsonUtility.ToJson(fixture.State), Is.EqualTo(before));
            Assert.That(fixture.Runtime.structureRuntime.ManaReserve, Is.EqualTo(wallet));

            OptionalBranchEditPreview failed = OptionalBranchStructuralEditService.PreviewConstruction(
                fixture.State, new OptionalBranchConstructionRequest { FloorInstanceId = "missing" },
                fixture.Runtime.completedResearch, fixture.BranchingResearch, fixture.Production,
                fixture.Configuration, fixture.Profile.Canonical);
            StructuralEconomyPreview failedEconomy = StructuralEconomyService.Preview(failed,
                fixture.State, investment, wallet, fixture.Economy);
            Assert.That(failedEconomy.IsAffordable, Is.False);
            Assert.That(JsonUtility.ToJson(fixture.State), Is.EqualTo(before));
            Assert.That(fixture.Runtime.structureRuntime.ManaReserve, Is.EqualTo(wallet));
        }

        [Test]
        public void BranchRemovalEconomyPreviewUsesHistoricalInvestmentFlooringAndCapacity()
        {
            var fixture = BranchFixture(2, out OptionalBranchEditPreview construction);
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.ConstructBranch(construction)));
            FloorRouteEdge edge = fixture.State.Floors[0].Layout.Edges.Single(value =>
                value.Classification == RouteClassification.Optional);
            OptionalBranchEditPreview removal = OptionalBranchStructuralEditService.PreviewRemoval(
                fixture.State, fixture.Runtime.corridorContent, new OptionalBranchRemovalRequest
                { FloorInstanceId = edge.FloorId, OptionalBranchId = edge.OptionalBranchId },
                fixture.Production, fixture.Configuration, fixture.Profile.Canonical);
            StructuralInvestmentRecord[] investment = Current(fixture).Investment
                .Select(value => value.Copy()).ToArray();
            investment.Single(value => value.StructureId == edge.EdgeId).ConstructionMana = 11d;

            StructuralEconomyPreview ordinary = StructuralEconomyService.Preview(removal,
                fixture.State, investment, 100d, fixture.Economy);
            Assert.That(ordinary.Operation, Is.EqualTo(StructuralEditOperation.OptionalBranchRemoval));
            Assert.That(ordinary.RefundBasis, Is.EqualTo(11d));
            Assert.That(ordinary.Refund, Is.EqualTo(Math.Floor(11d * fixture.Economy.RefundPercentage)));
            Assert.That(ordinary.CreditedRefund, Is.EqualTo(ordinary.Refund));
            Assert.That(ordinary.ResultingMana, Is.EqualTo(100d + ordinary.Refund));

            StructuralEconomyPreview capped = StructuralEconomyService.Preview(removal,
                fixture.State, investment, fixture.Economy.ManaCapacity - 4d, fixture.Economy);
            Assert.That(capped.RefundBasis, Is.EqualTo(11d));
            Assert.That(capped.Refund, Is.EqualTo(ordinary.Refund));
            Assert.That(capped.CreditedRefund, Is.EqualTo(4d));
            Assert.That(capped.ResultingMana, Is.EqualTo(fixture.Economy.ManaCapacity));
        }

        [Test]
        public void BranchConstructionContentCustodyDeletionAndReopenAreAtomic()
        {
            var fixture = BranchFixture(2, out OptionalBranchEditPreview preview);
            double before = fixture.Runtime.structureRuntime.ManaReserve;
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.ConstructBranch(preview)));
            fixture.Reopen();
            FloorRouteEdge edge = fixture.State.Floors[0].Layout.Edges.Single(value =>
                value.Classification == RouteClassification.Optional);
            Assert.That(edge.OptionalBranchId, Is.EqualTo(edge.EdgeId + ".branch"));
            Assert.That(edge.DestinationNodeId, Is.EqualTo(edge.EdgeId + ".dead-end"));
            Assert.That(fixture.State.Floors[0].Layout.Nodes.Single(value =>
                value.NodeId == edge.DestinationNodeId).Kind, Is.EqualTo(FloorRouteNodeKind.DeadEnd));
            Assert.That(fixture.Economy.TryCorridor(edge.CorridorDefinitionId,
                out double corridorPrice), Is.True);
            Assert.That(before - fixture.Runtime.structureRuntime.ManaReserve,
                Is.EqualTo(2d * corridorPrice));

            TileCoordinate[] tiles = edge.Footprint.OccupiedTiles;
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.PlaceCorridor(
                MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId,
                edge.FloorId, edge.OptionalBranchId, tiles[0])));
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.PlaceCorridor(
                MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.HiddenCacheOptionId,
                edge.FloorId, edge.OptionalBranchId, tiles[1])));
            fixture.Reopen();
            Assert.That(fixture.Runtime.corridorContent.Assignments, Has.Length.EqualTo(2));
            OptionalBranchEditPreview blocked = OptionalBranchStructuralEditService.PreviewRemoval(
                fixture.State, fixture.Runtime.corridorContent, new OptionalBranchRemovalRequest
                { FloorInstanceId = edge.FloorId, OptionalBranchId = edge.OptionalBranchId },
                fixture.Production, fixture.Configuration, fixture.Profile.Canonical);
            Assert.That(blocked.IsValid, Is.False);
            Assert.That(blocked.ReasonCodes, Does.Contain(OptionalBranchStructuralEditService.AssignedContentReason));

            foreach (string id in fixture.Runtime.corridorContent.Assignments.Select(value => value.AssignmentId).ToArray())
                fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Unassign(id)));
            fixture.Reopen();
            Assert.That(fixture.Runtime.corridorContent.Assignments, Is.Empty);
            Assert.That(fixture.State.LifecycleAndOwnership.ReturnedContents, Has.Length.EqualTo(2));
            ReturnedStructuralContent returned = fixture.State.LifecycleAndOwnership.ReturnedContents[0];
            double beforeRedeploy = fixture.Runtime.structureRuntime.ManaReserve;
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.RedeployCorridor(
                returned.AssignmentId, edge.FloorId, edge.OptionalBranchId, tiles[0])));
            CorridorContentAssignment redeployed = fixture.Runtime.corridorContent.Assignments.Single();
            Assert.That(redeployed.AssignmentId, Is.EqualTo(returned.AssignmentId));
            Assert.That(redeployed.CategoryId, Is.EqualTo(returned.CategoryId));
            Assert.That(redeployed.OptionId, Is.EqualTo(returned.OptionId));
            Assert.That(redeployed.Sequence, Is.EqualTo(returned.Sequence));
            Assert.That(fixture.Runtime.structureRuntime.ManaReserve, Is.EqualTo(beforeRedeploy));
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Unassign(redeployed.AssignmentId)));
            OptionalBranchEditPreview removal = OptionalBranchStructuralEditService.PreviewRemoval(
                fixture.State, fixture.Runtime.corridorContent, new OptionalBranchRemovalRequest
                { FloorInstanceId = edge.FloorId, OptionalBranchId = edge.OptionalBranchId },
                fixture.Production, fixture.Configuration, fixture.Profile.Canonical);
            Assert.That(removal.IsValid, Is.True, string.Join(",", removal.ReasonCodes));
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.RemoveBranch(removal)));
            fixture.Reopen();
            Assert.That(fixture.State.Floors[0].Layout.Edges.Any(value =>
                value.OptionalBranchId == edge.OptionalBranchId), Is.False);
            Assert.That(fixture.State.LifecycleAndOwnership.ReturnedContents.Select(value => value.AssignmentId),
                Is.EquivalentTo(fixture.Runtime.validatedCanonicalSpatialState.LifecycleAndOwnership.ReturnedContents
                    .Select(value => value.AssignmentId)));
        }

        [Test]
        public void RenovationCorridorConsequencesSurviveResetRecoveryAndReconstruction()
        {
            var fixture = BranchFixture(2, out var preview, PhaseFourTestSupport.ProductionProfile());
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.ConstructBranch(preview)));
            var floor = fixture.State.Floors.Single();
            var branch = floor.Layout.Edges.Single(edge => edge.Classification == RouteClassification.Optional);
            var original = branch.Footprint.OccupiedTiles.OrderBy(tile => tile.X).ToArray();
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.PlaceCorridor(
                MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId,
                floor.FloorInstanceId, branch.OptionalBranchId, original[0])));
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.PlaceCorridor(
                MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.HiddenCacheOptionId,
                floor.FloorInstanceId, branch.OptionalBranchId, original[1])));
            var service = DungeonBuilder.Tests.EditMode.ResearchDurableAcknowledgementTests.OpenService(fixture, out var current);
            service.ConfigureStructuralRemovalPolicy(fixture.RemovalPolicy);
            service.ConfigureBasicBranchingResearch(fixture.BranchingResearch);
            var loot = current.corridorContent.Assignments.Single(item => item.CategoryId == MvpDungeonPlacementIds.LootNodeCategoryId);
            var trap = current.corridorContent.Assignments.Single(item => item.CategoryId == MvpDungeonPlacementIds.TrapCategoryId);
            var store = service.CreateDungeonDraftStore();
            var context = service.DungeonDraftContext;
            var state = current.validatedCanonicalSpatialState;
            var draft = TransactionalDungeonDraft.Create(state, context, store);
            var before = fixture.FileSystem.ReadAllBytes(fixture.ActivePath);
            Assert.That(RequiredFloorTraversal.TryResolve(floor.Layout, out var route), Is.True);

            var reset = new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Reset };
            var returnLoot = new StructuralRouteRenovation
                { Kind = StructuralRouteRenovationKind.ReturnCorridorContent, TargetId = loot.AssignmentId };
            var cancelLoot = new StructuralRouteRenovation
                { Kind = StructuralRouteRenovationKind.CancelCorridorDisposition, TargetId = loot.AssignmentId };
            Apply(reset);
            Apply(returnLoot);
            Assert.That(service.AcceptRenovation(current, draft, returnLoot, out _), Is.False);
            Apply(cancelLoot);
            Assert.That(draft.CorridorDispositions(), Is.Empty);
            var cancelledDraft = TransactionalDungeonDraft.Recover(store.Read(), state, context, store, out var cancellationFailure);
            Assert.That(cancelledDraft, Is.Not.Null, cancellationFailure);
            Assert.That(cancelledDraft.CorridorDispositions(), Is.Empty);
            draft = cancelledDraft;
            Apply(returnLoot);
            Link(0, "route", "south");
            Link(1, "north", "route");
            SetBranch("east", original);
            Assert.That(service.DisplacedCorridorContents(current, draft, out var blocker).Single().AssignmentId, Is.EqualTo(loot.AssignmentId));
            Assert.That(blocker, Is.Null, "Restoring the original tile must preserve acknowledged custody intent");

            var shiftedFirst = new TileCoordinate(original[0].X, original[0].Y + 1);
            var shiftedSecond = new TileCoordinate(original[1].X, original[1].Y + 1);
            SetBranch("east.2", new[] { shiftedFirst, shiftedSecond, original[1] });
            var moveTrap = new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.ReassignCorridorContent,
                TargetId = trap.AssignmentId, DestinationNodeId = branch.OptionalBranchId, Anchor = original[1] };
            Apply(moveTrap);
            cancelLoot.FloorInstanceId = floor.FloorInstanceId;
            Assert.That(service.AcceptRenovation(current, draft, cancelLoot, out _), Is.False,
                "Cancellation cannot restore occupancy that another accepted disposition uses");
            SetBranch("east", new[] { original[0] });
            Assert.That(service.DisplacedCorridorContents(current, draft, out blocker).First().AssignmentId, Is.EqualTo(trap.AssignmentId));
            Assert.That(blocker, Is.EqualTo(CorridorRenovationConsequences.UnresolvedReason));
            Assert.That(service.CommitDungeonDraft(current, draft).Reason, Is.EqualTo(blocker));
            SetBranch("east", original);

            byte[] acknowledged = store.Read();
            Assert.That(DungeonDraftFormat.Parse(acknowledged).FormatVersion, Is.EqualTo(7));
            draft = TransactionalDungeonDraft.Recover(acknowledged, state, context, store, out string failure);
            Assert.That(draft, Is.Not.Null, failure);
            Assert.That(draft.CorridorDispositions(), Has.Length.EqualTo(2));
            CollectionAssert.AreEqual(before, fixture.FileSystem.ReadAllBytes(fixture.ActivePath));
            var quote = service.PreviewDungeonDraft(current, draft);
            Assert.That(quote.ContentAcquisitions, Is.Zero);
            fixture.FileSystem.EnableFailure(Operation.Replace, 1);
            var failed = service.CommitDungeonDraft(current, draft);
            fixture.FileSystem.DisableFailure();
            Assert.That(failed.IsSuccess, Is.False);
            CollectionAssert.AreEqual(before, fixture.FileSystem.ReadAllBytes(fixture.ActivePath));
            Assert.That(draft.Discard(), Is.True);
            CollectionAssert.AreEqual(before, fixture.FileSystem.ReadAllBytes(fixture.ActivePath));

            draft = TransactionalDungeonDraft.Create(state, context, store);
            Apply(reset); Apply(returnLoot); Link(0, "route", "south"); Link(1, "north", "route");
            SetBranch("east.2", new[] { shiftedFirst, shiftedSecond, original[1] });
            Apply(moveTrap);
            SetBranch("east", original);
            var committed = service.CommitDungeonDraft(current, draft);
            Assert.That(committed.IsSuccess, Is.True, committed.Reason);
            fixture.Reopen();
            var active = fixture.Runtime.corridorContent.Assignments.Single();
            Assert.That(active.AssignmentId, Is.EqualTo(trap.AssignmentId));
            Assert.That(active.Sequence, Is.EqualTo(trap.Sequence));
            Assert.That(active.OptionId, Is.EqualTo(trap.OptionId));
            Assert.That(active.Tile, Is.EqualTo(original[1]));
            var custody = fixture.State.LifecycleAndOwnership.ReturnedContents.Single();
            Assert.That(custody.AssignmentId, Is.EqualTo(loot.AssignmentId));
            Assert.That(custody.Sequence, Is.EqualTo(loot.Sequence));
            Assert.That(custody.OptionId, Is.EqualTo(loot.OptionId));
            Assert.That(fixture.Runtime.structureRuntime.ManaReserve, Is.EqualTo(quote.ResultingMana));

            void Apply(StructuralRouteRenovation intent)
            {
                intent.FloorInstanceId = floor.FloorInstanceId;
                Assert.That(service.AcceptRenovation(current, draft, intent, out string reason), Is.True, reason);
                TransactionalRoomConstructionTests.Flush(draft);
            }

            void Link(int index, string from, string to) => Apply(new StructuralRouteRenovation
            {
                Kind = StructuralRouteRenovationKind.Connect, SourceNodeId = route[index].NodeId,
                DestinationNodeId = route[index + 1].NodeId,
                Connections = new[] { new AuthoredRouteGeometry { SourcePointId = from, DestinationPointId = to } }
            });

            void SetBranch(string from, TileCoordinate[] tiles) => Apply(new StructuralRouteRenovation
            {
                Kind = StructuralRouteRenovationKind.ConnectBranch, SourceNodeId = route[1].NodeId,
                TargetId = draft.ReadModel.Floors.Single().Layout.Edges.SingleOrDefault(edge =>
                    edge.Classification == RouteClassification.Optional)?.EdgeId,
                Connections = new[] { new AuthoredRouteGeometry { SourcePointId = from, DestinationPointId = "", Passage = tiles } }
            });
        }

        [Test]
        public void RenovationQuotesConserveCorridorInvestmentAndIncludeProspectiveCommands()
        {
            var fixture = BranchFixture(4, out var preview, PhaseFourTestSupport.ProductionProfile());
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.ConstructBranch(preview)));
            var service = DungeonBuilder.Tests.EditMode.ResearchDurableAcknowledgementTests.OpenService(fixture, out var current);
            service.ConfigureStructuralRemovalPolicy(fixture.RemovalPolicy);
            service.ConfigureBasicBranchingResearch(fixture.BranchingResearch);
            var state = current.validatedCanonicalSpatialState;
            var floor = state.Floors.Single();
            var branch = floor.Layout.Edges.Single(edge => edge.Classification == RouteClassification.Optional);
            var tiles = branch.Footprint.OccupiedTiles.OrderBy(tile => tile.X).ToArray();
            var context = service.DungeonDraftContext;
            var store = service.CreateDungeonDraftStore();
            var draft = TransactionalDungeonDraft.Create(state, context, store);
            Assert.That(fixture.Economy.TryCorridor(branch.CorridorDefinitionId, out double unit), Is.True);
            var move = new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.MoveStructure,
                TargetId = floor.Layout.Rooms.Single().RoomInstanceId, Anchor = new TileCoordinate(4, 5) };
            var moving = Preview(move);
            Assert.That(moving.Cost, Is.GreaterThan(0));
            Assert.That(draft.CommandCount, Is.Zero);
            Apply(move);
            AssertThatSameSettlement(moving, service.PreviewDungeonDraft(current, draft));
            Restart();

            Apply(Connect("east", tiles[0], branch.EdgeId));
            var shorter = service.PreviewDungeonDraft(current, draft);
            Assert.That(shorter.Cost, Is.Zero);
            Assert.That(shorter.Refund, Is.Zero);
            Assert.That(shorter.ForfeitedInvestment, Is.EqualTo(3 * unit));
            Restart();

            var disjoint = new TileCoordinate(tiles[0].X, tiles[0].Y + 1);
            Apply(Connect("east.2", disjoint, branch.EdgeId));
            var rebuilt = service.PreviewDungeonDraft(current, draft);
            Assert.That(rebuilt.ReusedInvestment, Is.EqualTo(unit));
            Assert.That(rebuilt.ForfeitedInvestment, Is.EqualTo(3 * unit));
            Assert.That(rebuilt.RefundBasis, Is.Zero);
            Restart();

            var retire = new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Retire, TargetId = branch.EdgeId };
            var prospectiveRetirement = Preview(retire);
            Assert.That(prospectiveRetirement.RefundBasis, Is.EqualTo(4 * unit));
            Assert.That(draft.CommandCount, Is.Zero);
            Apply(retire);
            AssertThatSameSettlement(prospectiveRetirement, service.PreviewDungeonDraft(current, draft));
            Apply(Connect("east.2", disjoint, null));
            var settlement = service.PreviewDungeonDraft(current, draft);
            Assert.That(settlement.RefundBasis, Is.EqualTo(3 * unit));
            Assert.That(settlement.ReusedInvestment, Is.EqualTo(unit));
            Assert.That(settlement.ForfeitedInvestment, Is.EqualTo(settlement.RefundBasis - settlement.Refund));
            Assert.That(settlement.Cost, Is.Zero);
            var paidBefore = Current(fixture).Investment.Sum(item => item.ConstructionMana + item.RenovationMana);
            Assert.That(settlement.RetainedInvestment + settlement.ReusedInvestment +
                settlement.ForfeitedInvestment + settlement.Refund, Is.EqualTo(paidBefore));
            var result = service.CommitDungeonDraft(current, draft);
            Assert.That(result.IsSuccess, Is.True, result.Reason);
            fixture.Reopen();
            Assert.That(fixture.Runtime.structureRuntime.ManaReserve, Is.EqualTo(settlement.ResultingMana));
            Assert.That(Current(fixture).Investment.Single(item => item.StructureId == branch.EdgeId).ConstructionMana,
                Is.EqualTo(unit));
            StructuralEconomyService.RefreshBalance(settlement, fixture.Economy.ManaCapacity - 1, fixture.Economy);
            Assert.That(settlement.CreditedRefund, Is.EqualTo(1));
            Assert.That(settlement.Refund - settlement.CreditedRefund, Is.GreaterThan(0));
            Assert.That(settlement.ForfeitedInvestment, Is.EqualTo(settlement.RefundBasis - settlement.Refund));

            StructuralRouteRenovation Connect(string from, TileCoordinate tile, string target) => new StructuralRouteRenovation
            {
                Kind = StructuralRouteRenovationKind.ConnectBranch, SourceNodeId = branch.SourceNodeId, TargetId = target,
                Connections = new[] { new AuthoredRouteGeometry { SourcePointId = from, DestinationPointId = "", Passage = new[] { tile } } }
            };
            StructuralEconomyPreview Preview(StructuralRouteRenovation intent)
            {
                intent.FloorInstanceId = floor.FloorInstanceId;
                var candidate = service.PreviewRenovation(current, draft, intent, out var quote);
                Assert.That(candidate.IsValid, Is.True, candidate.Reason);
                Assert.That(quote, Is.Not.Null);
                return quote;
            }
            void Apply(StructuralRouteRenovation intent)
            {
                intent.FloorInstanceId = floor.FloorInstanceId;
                Assert.That(service.AcceptRenovation(current, draft, intent, out string reason), Is.True, reason);
                TransactionalRoomConstructionTests.Flush(draft);
            }
            void Restart()
            {
                Assert.That(draft.Discard(), Is.True);
                draft = TransactionalDungeonDraft.Create(state, context, store);
            }
            static void AssertThatSameSettlement(StructuralEconomyPreview expected, StructuralEconomyPreview actual)
            {
                Assert.That(actual.Cost, Is.EqualTo(expected.Cost));
                Assert.That(actual.RefundBasis, Is.EqualTo(expected.RefundBasis));
                Assert.That(actual.ForfeitedInvestment, Is.EqualTo(expected.ForfeitedInvestment));
                Assert.That(actual.ResultingMana, Is.EqualTo(expected.ResultingMana));
            }
        }

        [Test]
        public void ResearchedBentOptionalBranchProcessesThreeTrapsAndTerminalLootOnce()
        {
            var inputs = PhaseFourTestSupport.AuthoredInputs((config, _) =>
            {
                // Exercise a taken branch deterministically. Production tuning is untouched.
                config.PhaseFiveB.BranchDecision.SkipThreshold = -1;
                config.PhaseFiveB.BranchDecision.EnterThreshold = -.99;
                foreach (var profile in config.PhaseFiveB.BranchDecision.ProfileMinimums) profile.MinimumSurvivability = 0;
            });
            var f = BranchFixture(3, out var built, PhaseFourTestSupport.ProductionProfile(), inputs, productionTrapRules: true);
            const string tierOne = "research.project.corridor_trap_capacity_i";
            const string tierTwo = "research.project.corridor_trap_capacity_ii";
            f.Runtime.completedResearch.ProjectIds = f.Runtime.completedResearch.ProjectIds
                .Concat(new[] { f.Configuration.MvpFirstSessionObjective.AnalysisResearchProjectId, tierOne })
                .OrderBy(id => id, StringComparer.Ordinal).ToArray();
            f.Accept(f.Execute(DetachedCanonicalMutationRequest.ConstructBranch(built)));
            var floor = f.State.Floors.Single();
            var edge = floor.Layout.Edges.Single(link => link.Classification == RouteClassification.Optional);
            var start = edge.Footprint.OccupiedTiles.OrderBy(tile => tile.X).First();
            var route = new[] { start, Offset(1, 0), Offset(2, 0), Offset(2, 1), Offset(3, 1), Offset(4, 1) };
            var draft = TransactionalDungeonDraft.Create(f.State, TransactionalRoomConstructionTests.Context(f),
                new FileDungeonDraftStore(f.ActivePath + ".editor-draft", f.FileSystem, f.Profile));
            Assert.That(draft.AcceptRenovation(new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.ConnectBranch,
                FloorInstanceId = floor.FloorInstanceId, SourceNodeId = edge.SourceNodeId, TargetId = edge.EdgeId,
                Connections = new[] { new AuthoredRouteGeometry { SourcePointId = "east", DestinationPointId = "", Passage = route } } }),
                Is.True, draft.Reason);
            TransactionalRoomConstructionTests.Flush(draft);
            f.Accept(PhaseSixA4Tests.Writer(f).CommitDungeonDraft(f.ActivePath, f.FileSystem, f.Session, f.Runtime, draft));
            const string trap = MvpDungeonPlacementIds.TrapCategoryId;
            const string snare = MvpDungeonPlacementIds.SnareTrapOptionId;
            const string spike = MvpDungeonPlacementIds.SpikeTrapOptionId;
            const string sigil = MvpDungeonPlacementIds.ChillingSigilOptionId;
            f.Accept(Place(trap, snare, 0));
            f.Accept(Place(trap, spike, 2));
            var original = f.Session.GetCurrentBytes();
            Assert.That(Place(trap, sigil, 4).Reason, Is.EqualTo(CorridorContentMutationService.CapacityReason));
            CollectionAssert.AreEqual(original, f.FileSystem.ReadAllBytes(f.ActivePath));
            f.Runtime.completedResearch.ProjectIds = f.Runtime.completedResearch.ProjectIds.Append(tierTwo)
                .OrderBy(id => id, StringComparer.Ordinal).ToArray();
            const string loot = MvpDungeonPlacementIds.LootNodeCategoryId;
            const string cache = MvpDungeonPlacementIds.HiddenCacheOptionId;
            Assert.That(Place(loot, cache, 4).Reason, Is.EqualTo(CorridorContentMutationService.LootTerminalReason));
            f.Accept(Place(loot, cache, 5));
            f.Accept(Place(trap, sigil, 4));
            Assert.That(Place(trap, spike, 5).Reason, Is.EqualTo(CorridorContentMutationService.OccupiedReason));
            f.Reopen();
            Assert.That(f.Runtime.corridorContent.Assignments, Has.Length.EqualTo(4));

            var owned = Current(f);
            var authored = f.Context.RecoveryInputs;
            var profile = authored.OneFloor.CreateProfile(f.Profile.Canonical.ForSchema(13).Serialized);
            var snapshot = ActiveFloorRunSnapshot.Create(owned, f.Production, f.Configuration, f.Profile.Canonical, authored.Loot,
                null, f.Runtime, RunPostureResolver.BalancedId, authored.TrapPermission(owned.CompletedResearch));
            var run = new RunSimulationService(f.Configuration, authored.Loot).StartTimedCombatSnapshot(1, snapshot, authored.OneFloor.Timing);
            try
            {
                var bounds = TrapAdmissionAssurance.Check(run, profile, authored.OneFloor.MaximumBoundaryEvents);
                var steps = new System.Collections.Generic.List<RunStep>();
                while (!run.IsTerminal)
                    steps.AddRange(run.AdvanceCanonicalTrapBoundary(run.NextDueTime().Value, captured =>
                        captured.OptionId == spike ? TrapAuthorization.Unready : TrapAuthorization.Activated));
                var visited = steps.Where(step => step.Kind == RunStepKind.TrapTrigger).ToArray();
                CollectionAssert.AreEqual(new[] { route[0], route[2], route[4] }, visited.Select(step => step.Position));
                CollectionAssert.AreEqual(new[] { "run.trap.activated", "run.trap.unready", "run.trap.activated" },
                    visited.Select(step => step.TrapAuthorizationReason));
                Assert.That(steps.Count(step => step.Kind == RunStepKind.LootInteraction && step.Position.Equals(route[5])), Is.EqualTo(1));
                Assert.That(steps.Count(step => step.Kind == RunStepKind.BranchReturn), Is.EqualTo(1));
                Assert.That(run.TrapDecisions.Count, Is.EqualTo(3));
                Assert.That(run.NextOrdinal, Is.LessThanOrEqualTo(bounds.ScheduledEvents));
                Assert.That(run.ExportCheckpoint(profile.Checkpoints).GetBytes().LongLength, Is.LessThanOrEqualTo(bounds.Bytes));
            }
            finally { run.Abandon(); }

            TileCoordinate Offset(int x, int y) => new TileCoordinate(start.X + x, start.Y + y);
            DetachedCanonicalWriteResult Place(string category, string option, int tile) => f.Execute(
                DetachedCanonicalMutationRequest.PlaceCorridor(category, option, floor.FloorInstanceId, edge.OptionalBranchId, route[tile]));
        }

        [Test]
        public void OneTileBranchCannotShareTrapAndLootTile()
        {
            var fixture = BranchFixture(1, out OptionalBranchEditPreview preview);
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.ConstructBranch(preview)));
            FloorRouteEdge edge = fixture.State.Floors[0].Layout.Edges.Single(value =>
                value.Classification == RouteClassification.Optional);
            TileCoordinate tile = edge.Footprint.OccupiedTiles.Single();
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.PlaceCorridor(
                MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId,
                edge.FloorId, edge.OptionalBranchId, tile)));
            DetachedCanonicalWriteResult rejected = fixture.Execute(
                DetachedCanonicalMutationRequest.PlaceCorridor(MvpDungeonPlacementIds.LootNodeCategoryId,
                    MvpDungeonPlacementIds.HiddenCacheOptionId, edge.FloorId, edge.OptionalBranchId, tile));
            Assert.That(rejected.IsSuccess, Is.False);
            Assert.That(rejected.Reason, Is.EqualTo(CorridorContentMutationService.OccupiedReason));
            Assert.That(fixture.Runtime.corridorContent.Assignments, Has.Length.EqualTo(1));
        }

        [Test]
        public void KnowledgeApplicabilityUsesDeterministicTopologyFingerprint()
        {
            var fixture = BranchFixture(2, out OptionalBranchEditPreview preview);
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.ConstructBranch(preview)));
            FloorRouteEdge edge = fixture.State.Floors[0].Layout.Edges.Single(value =>
                value.Classification == RouteClassification.Optional);
            Assert.That(BranchTopologyFingerprint.TryCompute(fixture.State, edge.FloorId,
                edge.OptionalBranchId, out string fingerprint), Is.True);
            var record = new BranchKnowledgeRecord { FloorInstanceId = edge.FloorId,
                OptionalBranchId = edge.OptionalBranchId, EdgeId = edge.EdgeId,
                TopologyFingerprint = fingerprint, TopologyKnown = true,
                IncentiveKnown = false, DangerKnown = false, ConfidenceKnown = false };
            Assert.That(BranchTopologyFingerprint.IsApplicable(record, fixture.State), Is.True);
            DetachedCanonicalSpatialSaveState changed = preview.DetachedCandidate;
            changed.Floors[0].Layout.Edges.Single(value => value.EdgeId == edge.EdgeId)
                .Footprint = new ResolvedTileFootprint(new[] { edge.Footprint.OccupiedTiles[0] });
            Assert.That(BranchTopologyFingerprint.IsApplicable(record, changed), Is.False);
        }

        [Test]
        public void BranchRemovalDeletesMatchingKnowledgeInTheSameAtomicMutation()
        {
            var fixture = BranchFixture(2, out OptionalBranchEditPreview construction);
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.ConstructBranch(construction)));
            FloorRouteEdge edge = fixture.State.Floors[0].Layout.Edges.Single(value =>
                value.Classification == RouteClassification.Optional);
            Assert.That(BranchTopologyFingerprint.TryCompute(fixture.State, edge.FloorId,
                edge.OptionalBranchId, out string fingerprint), Is.True);
            var knowledge = new SharedBranchKnowledgeAuthority { Records = new[]
            {
                new BranchKnowledgeRecord { FloorInstanceId = edge.FloorId,
                    OptionalBranchId = edge.OptionalBranchId, EdgeId = edge.EdgeId,
                    TopologyFingerprint = fingerprint, TopologyKnown = true }
            }};
            DetachedCompleteSaveValidationResult current = Current(fixture);
            DetachedRecognizedSaveStateSnapshotResult snapshot =
                DetachedRecognizedSaveStateSnapshot.Capture(fixture.Runtime, fixture.Profile);
            DetachedCanonicalSaveSessionResult prepared = fixture.Session.PrepareLiveReplacement(
                snapshot, fixture.State, current.Investment, current.CorridorContent, knowledge);
            Assert.That(prepared.IsSuccess, Is.True, prepared.Reason);
            byte[] withKnowledge = prepared.Update.GetBytes();
            fixture.FileSystem.Seed(fixture.ActivePath, withKnowledge);
            fixture.Session = DetachedCanonicalSaveSession.Open(withKnowledge,
                fixture.Context, fixture.Profile).Session;
            fixture.Reopen();
            Assert.That(Current(fixture).BranchKnowledge.Records, Has.Length.EqualTo(1));

            OptionalBranchEditPreview removal = OptionalBranchStructuralEditService.PreviewRemoval(
                fixture.State, fixture.Runtime.corridorContent, new OptionalBranchRemovalRequest
                { FloorInstanceId = edge.FloorId, OptionalBranchId = edge.OptionalBranchId },
                fixture.Production, fixture.Configuration, fixture.Profile.Canonical);
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.RemoveBranch(removal)));
            Assert.That(fixture.State.Floors[0].Layout.Edges.Any(value =>
                value.OptionalBranchId == edge.OptionalBranchId), Is.False);
            Assert.That(Current(fixture).BranchKnowledge.Records, Is.Empty);
            fixture.Reopen();
            Assert.That(Current(fixture).BranchKnowledge.Records, Is.Empty);
        }

        [Test]
        public void OptionalBranchDoesNotChangeRequiredRouteOrRunOutcome()
        {
            var fixture = BranchFixture(2, out OptionalBranchEditPreview preview);
            CanonicalMvpRouteProjectionResult beforeProjection =
                CanonicalMvpRouteProjection.InspectWithProductionContent(fixture.Runtime,
                    fixture.Production);
            Assert.That(beforeProjection.AuthorityState,
                Is.EqualTo(CanonicalMvpRuntimeAuthorityState.ValidatedCanonical));
            string beforeRoute = JsonUtility.ToJson(new RouteHolder { Rooms = beforeProjection.Rooms });
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.ConstructBranch(preview)));
            FloorRouteEdge edge = fixture.State.Floors[0].Layout.Edges.Single(value =>
                value.Classification == RouteClassification.Optional);
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.PlaceCorridor(
                MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId,
                edge.FloorId, edge.OptionalBranchId, edge.Footprint.OccupiedTiles[0])));
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.PlaceCorridor(
                MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.HiddenCacheOptionId,
                edge.FloorId, edge.OptionalBranchId, edge.Footprint.OccupiedTiles[1])));
            CanonicalMvpRouteProjectionResult afterProjection =
                CanonicalMvpRouteProjection.InspectWithProductionContent(fixture.Runtime,
                    fixture.Production);
            Assert.That(JsonUtility.ToJson(new RouteHolder { Rooms = afterProjection.Rooms }),
                Is.EqualTo(beforeRoute));
            Assert.That(afterProjection.Rooms.Any(value => value.RoomInstanceId == edge.DestinationNodeId),
                Is.False);

            var service = new RunSimulationService(fixture.Configuration);
            var runtime = new StructureRuntimeState { Heat = 3d, ManaReserve = 20d };
            string knowledgeBefore = JsonUtility.ToJson(fixture.Runtime.sharedBranchKnowledge);
            RunOutcomeRecord firstRun = service.SimulateRoute(runtime, 123L, 7,
                RunPostureResolver.BalancedId, beforeProjection.Rooms);
            RunOutcomeRecord secondRun = service.SimulateRoute(new StructureRuntimeState
                { Heat = 3d, ManaReserve = 20d }, 123L, 7,
                RunPostureResolver.BalancedId, afterProjection.Rooms);
            Assert.That(JsonUtility.ToJson(secondRun), Is.EqualTo(JsonUtility.ToJson(firstRun)));
            Assert.That(secondRun.Party.Members.Select(m => m.CurrentHealth),
                Is.EqualTo(firstRun.Party.Members.Select(m => m.CurrentHealth)));
            Assert.That(secondRun.EncounterEvents.Select(e => e.AssignmentId),
                Is.EqualTo(firstRun.EncounterEvents.Select(e => e.AssignmentId)));
            Assert.That(secondRun.EncounterEvents.Any(e => e.AssignmentId.StartsWith(edge.EdgeId, StringComparison.Ordinal)), Is.False);
            Assert.That(JsonUtility.ToJson(fixture.Runtime.sharedBranchKnowledge), Is.EqualTo(knowledgeBefore));
        }

        [Serializable]
        private sealed class RouteHolder
        {
            public MvpOrderedRouteRoom[] Rooms;
        }

        private static DetachedCanonicalWriteAuthorityTests.Fixture BranchFixture(int length,
            out OptionalBranchEditPreview preview, SaveSpatialMigrationLimitsProfile workload = null,
            byte[][] inputs = null, bool productionTrapRules = false)
        {
            var fixture = DetachedCanonicalWriteAuthorityTests.Fixture.Create(null, workloadProfile: workload,
                recoveryInputBytes: inputs, productionTrapRules: productionTrapRules);
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Place(
                MvpDungeonPlacementIds.RoomCategoryId, MvpDungeonPlacementIds.BasicRoomOptionId)));
            fixture.Runtime.completedResearch = new CompletedResearchState
            { ProjectIds = new[] { BasicBranchingResearchAuthority.ResearchId } };
            SavedSpatialFloor floor = fixture.State.Floors.Single();
            FloorRouteNode room = floor.Layout.Nodes.Single(value => value.Kind == FloorRouteNodeKind.Room);
            preview = OptionalBranchStructuralEditService.PreviewConstruction(fixture.State,
                new OptionalBranchConstructionRequest { FloorInstanceId = floor.FloorInstanceId,
                    OriginNodeId = room.NodeId, OriginConnectionPointId = "east", CorridorLength = length },
                fixture.Runtime.completedResearch, fixture.BranchingResearch, fixture.Production,
                fixture.Configuration, fixture.Profile.Canonical);
            Assert.That(preview.IsValid, Is.True, string.Join(",", preview.ReasonCodes));
            return fixture;
        }

        private static DetachedCompleteSaveValidationResult Current(
            DetachedCanonicalWriteAuthorityTests.Fixture fixture) =>
            DetachedCompleteSaveContract.ParseValidateAndRoundTrip(
                fixture.Session.GetCurrentBytes(), fixture.Context);

        private static byte[] FrozenSchemaWithDeadEnd(byte[] schemaTen, int schemaVersion)
        {
            string text = Encoding.UTF8.GetString(schemaTen);
            text = RemovePrimaryTail(text, PhaseFiveSaveContracts.CorridorOwnerName);
            if (schemaVersion < 9) text = RemovePrimaryTail(text, "structuralInvestment");
            if (schemaVersion < 8) text = RemovePrimaryTail(text, "structuralLifecycleAndOwnership");
            return Encoding.UTF8.GetBytes(text.Replace("\"schemaVersion\":10",
                "\"schemaVersion\":" + schemaVersion));
        }

        private static string RemovePrimaryTail(string text, string member)
        {
            int start = text.IndexOf(",\"" + member + "\":", StringComparison.Ordinal);
            Assert.That(start, Is.GreaterThanOrEqualTo(0), member);
            return text.Remove(start, text.Length - 2 - start);
        }
    }
}
#endif
