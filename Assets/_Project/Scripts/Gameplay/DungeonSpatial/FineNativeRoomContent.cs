using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Native edits project canonical ownership and investment together with the
    // precise placement record. The displayed structural tile carries no placement authority.
    internal static class FineNativeRoomContent
    {
        private const string Invalid = "fine.placement.invalid_room_content";
        // A fixture whose oriented footprint leaves its room or passage segment. Preview,
        // commit and restore all refuse with this one localized reason.
        internal const string BlockedReason = "fine.placement.blocked", LootUnreachableReason = "fine.placement.loot_unreachable";
        internal const string WayClosedReason = "fine.placement.way_closed", RoomClosedReason = "fine.placement.room_closed",
            ResearchNeededReason = "fine.placement.research_needed", LevelResearchNeededReason = "fine.placement.level_research_needed";
        internal const string OutsideBoundsReason = "fine.placement.outside_bounds";
        internal const string Owner = "fineRoomPlacements";
        internal static string RemovalIdentity(StructuralContentRemovalPolicySnapshot policy) =>
            policy == null ? null : SpatialContractSha256.Compute(Encoding.UTF8.GetBytes(SaveJson.Write(policy.Value)));

        internal sealed class Placement
        {
            internal readonly string AssignmentId, FloorInstanceId, RoomInstanceId, EdgeId, EdgeLineage;
            internal readonly int? Segment;
            internal readonly FineCell Local;
            internal readonly CardinalOrientation Orientation;
            internal readonly double PaidMana;
            internal readonly bool InCustody;

            internal Placement(string assignmentId, string floorId, FineDraftLocation location, double paid)
            {
                AssignmentId = assignmentId; FloorInstanceId = floorId; RoomInstanceId = location.RoomInstanceId ?? string.Empty;
                EdgeId = location.EdgeId ?? string.Empty; EdgeLineage = location.EdgeLineage ?? string.Empty;
                Segment = EdgeId.Length == 0 ? (int?)null : location.Segment;
                Local = new FineCell(location.X, location.Y);
                Orientation = (CardinalOrientation)location.QuarterTurns;
                PaidMana = paid;
            }

            private Placement(Placement previous)
            {
                AssignmentId = previous.AssignmentId; FloorInstanceId = previous.FloorInstanceId;
                RoomInstanceId = previous.RoomInstanceId; Local = previous.Local; Orientation = previous.Orientation;
                EdgeId = previous.EdgeId; EdgeLineage = previous.EdgeLineage; Segment = previous.Segment;
                PaidMana = previous.PaidMana; InCustody = true;
            }

            internal Placement ReturnToCustody() => new Placement(this);

            internal bool Matches(FineDraftLocation location) => RoomInstanceId == (location.RoomInstanceId ?? string.Empty) &&
                EdgeId == (location.EdgeId ?? string.Empty) && EdgeLineage == (location.EdgeLineage ?? string.Empty) &&
                (Segment ?? -1) == location.Segment && Local.X == location.X && Local.Y == location.Y && (int)Orientation == location.QuarterTurns;

            internal FineDetachedForeground.Address ToForegroundAddress() =>
                new FineDetachedForeground.Address(AssignmentId, Local, Orientation, Segment);
        }

        internal sealed class Effect
        {
            internal readonly DetachedCanonicalSpatialSaveState Spatial;
            internal readonly StructuralInvestmentRecord[] Investment;
            internal readonly CorridorContentAuthority Corridors;
            internal readonly TrapApparatusState Apparatus;
            internal readonly MonsterContinuityState Continuity;
            internal readonly Placement[] Placements;
            internal readonly double Mana;
            internal readonly StructuralEconomyPreview Quote;
            internal readonly IReadOnlyDictionary<string, IReadOnlyList<FineCell>> Footprints;
            /// <summary>What visitors still know about side branches after building. Null when that did not change.</summary>
            internal SharedBranchKnowledgeAuthority Knowledge;

            internal Effect(DetachedCanonicalSpatialSaveState spatial, StructuralEconomyPreview quote,
                CorridorContentAuthority corridors, TrapApparatusState apparatus, MonsterContinuityState continuity, Placement[] placements,
                Dictionary<string, IReadOnlyList<FineCell>> footprints)
            {
                Spatial = spatial; Investment = quote.Investment; Corridors = corridors; Apparatus = apparatus;
                Continuity = continuity; Placements = placements; Mana = quote.ResultingMana; Quote = quote;
                Footprints = new System.Collections.ObjectModel.ReadOnlyDictionary<string, IReadOnlyList<FineCell>>(footprints);
            }
        }

        internal static Effect Apply(DetachedCanonicalSpatialSaveState before, StructuralInvestmentRecord[] investment,
            CorridorContentAuthority corridors, SharedBranchKnowledgeAuthority knowledge, TrapApparatusState apparatus,
            MonsterContinuityState monsters, IReadOnlyList<Placement> priorPlacements, SaveData runtime,
            FineRoomContentIntent intent, DetachedCurrentTargetValidationContext context, ISet<string> drafted = null,
            Func<string, bool> mayStillMeet = null)
        {
            var pricing = context.FineContentPricing;
            if (pricing == null || pricing.Identity != intent.PriceIdentity || !intent.HasExactPayload ||
                runtime.structureRuntime.PlacementLocked ||
                !CanonicalSpatialSaveContracts.TryCanonicalize(before, context.Limits.Spatial, out var candidate))
                throw new InvalidDataException(Invalid);
            var inputs = context.RecoveryInputs;
            var workingCorridor = PhaseFiveSaveContracts.Canonicalize(corridors);
            var permission = inputs.TrapPermission(runtime.completedResearch);
            var placements = priorPlacements.ToDictionary(item => item.AssignmentId, StringComparer.Ordinal);
            var custody = intent as FineRoomCustodyIntent;
            var roster = intent as FineRoomRosterIntent;
            var monsterChanges = new List<MonsterDraftIntent>();
            var trapRetirements = new List<string>();
            if ((custody?.Returns.Length > 0 || roster?.Transfers.Length > 0) && RemovalIdentity(context.FineRemovalPolicy) != custody.RemovalIdentity)
                throw new InvalidDataException(StructuralContentRemovalPolicyAuthority.MissingOrUnresolvedReason);

            foreach (var retired in roster?.Retirements ?? Array.Empty<FineRetirement>()) Retire(retired);
            foreach (var returned in custody?.Returns ?? Array.Empty<string>()) Return(returned, intent.FloorInstanceId);
            // Moving to another floor is one action of the player: out of the one floor and into this one.
            foreach (var transfer in roster?.Transfers ?? Array.Empty<FineRoomTransfer>())
            {
                Return(transfer.AssignmentId, transfer.SourceFloorInstanceId);
                Redeploy(transfer.AssignmentId, transfer.Location);
            }

            foreach (var edit in intent.Moves)
            {
                if (!placements.TryGetValue(edit.AssignmentId, out var prior) || prior.InCustody || prior.FloorInstanceId != intent.FloorInstanceId ||
                    !prior.Matches(edit.Source) || prior.Matches(edit.Destination))
                    throw new InvalidDataException(TransactionalDungeonDraft.StaleReason);
                if (prior.Segment.HasValue)
                {
                    var stored = workingCorridor.Assignments.Single(item => item.AssignmentId == prior.AssignmentId);
                    var destination = ResolveDestination(edit.Destination);
                    workingCorridor.Assignments = workingCorridor.Assignments.Where(item => item.AssignmentId != stored.AssignmentId).ToArray();
                    Require(CorridorContentMutationService.PlaceExisting(candidate, workingCorridor, stored, intent.FloorInstanceId,
                        destination.Key, destination.Tile, context.Production, permission));
                }
                else
                {
                    var active = candidate.Floors.Single(floor => floor.FloorInstanceId == prior.FloorInstanceId)
                        .RoomContents.Assignments.Single(assignment => assignment.AssignmentId == prior.AssignmentId);
                    active.RoomLocalPosition = DisplayTile(edit.Destination);
                }
                placements[prior.AssignmentId] = new Placement(prior.AssignmentId, prior.FloorInstanceId, edit.Destination, prior.PaidMana);
            }
            foreach (var redeployed in custody?.Redeployments ?? Array.Empty<FineRoomRedeployment>())
                Redeploy(redeployed.AssignmentId, redeployed.Location);
            for (int index = 0; index < intent.Purchases.Length; index++)
            {
                var purchase = intent.Purchases[index];
                var floor = candidate.Floors.Single(value => value.FloorInstanceId == intent.FloorInstanceId);
                bool monster = purchase.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId;
                // A monster can be hired in a form. It stands in the room as its kind, and only the monster itself knows its form.
                string form = monster && inputs.Progression.IsForm(purchase.OptionId) ? purchase.OptionId : null;
                string option = form == null ? purchase.OptionId : inputs.Progression.KindOf(form);
                if (!pricing.TryPrice(purchase.CategoryId, option, out double paid) || monster && !inputs.Progression.IsKind(option))
                    throw new InvalidDataException(Invalid);
                if (inputs.ResearchProjects.Missing(option, runtime.completedResearch) != null ||
                    inputs.ResearchProjects.Missing(form, runtime.completedResearch) != null)
                    throw new InvalidDataException(ResearchNeededReason);
                long sequence = floor.RoomContents.NextSequence;
                string assignmentId;
                if (purchase.Location.Segment >= 0)
                {
                    var destination = ResolveDestination(purchase.Location);
                    Require(CorridorContentMutationService.Acquire(candidate, workingCorridor, purchase.CategoryId, option,
                        intent.FloorInstanceId, destination.Key, destination.Tile, context.Production, permission));
                    assignmentId = workingCorridor.Assignments.Single(item => item.FloorInstanceId == floor.FloorInstanceId &&
                        item.Sequence == sequence).AssignmentId;
                }
                else
                {
                    ApplyMutation(DetachedCanonicalMutationRequest.Place(purchase.CategoryId, option,
                        purchase.Location.RoomInstanceId, intent.FloorInstanceId, DisplayTile(purchase.Location)));
                    assignmentId = candidate.Floors.Single(value => value.FloorInstanceId == floor.FloorInstanceId)
                        .RoomContents.Assignments.Single(value => value.Sequence == sequence).AssignmentId;
                }
                placements.Add(assignmentId, new Placement(assignmentId, intent.FloorInstanceId, purchase.Location, paid));
                int level = roster?.PurchaseLevels.Length > 0 ? roster.PurchaseLevels[index] : form != null ? inputs.Monsters.InitialLevel : 0;
                if (level > 0)
                {
                    RequireLevel(level);
                    monsterChanges.Add(new MonsterDraftIntent { Operation = MonsterDraftOperation.Recruit, FloorId = intent.FloorInstanceId,
                        RoomId = purchase.Location.RoomInstanceId, NewOptionId = option, NewProfile = form, AcquiredId = assignmentId,
                        TargetLevel = level, Position = DisplayTile(purchase.Location) });
                }
            }
            // Beyond the highest level of all, the rules of the levels refuse it themselves.
            void RequireLevel(int level)
            {
                if (level > inputs.ResearchProjects.MonsterLevelLimit(runtime.completedResearch) && level <= inputs.Progression.MaximumLevel)
                    throw new InvalidDataException(LevelResearchNeededReason);
            }
            foreach (var advance in roster?.Advances ?? Array.Empty<FineMonsterAdvance>())
            {
                RequireLevel(advance.TargetLevel);
                if (!placements.TryGetValue(advance.AssignmentId, out var prior) || !prior.InCustody && prior.FloorInstanceId != intent.FloorInstanceId)
                    throw new InvalidDataException(TransactionalDungeonDraft.StaleReason);
                monsterChanges.Add(new MonsterDraftIntent { Operation = MonsterDraftOperation.Advance, AssignmentId = advance.AssignmentId,
                    ExpectedOptionId = advance.OptionId, ExpectedLevel = advance.Level, TargetLevel = advance.TargetLevel });
            }
            foreach (var change in roster?.Classes ?? Array.Empty<FineClassChange>())
            {
                if (!placements.TryGetValue(change.AssignmentId, out var prior) || !prior.InCustody && prior.FloorInstanceId != intent.FloorInstanceId)
                    throw new InvalidDataException(TransactionalDungeonDraft.StaleReason);
                if (inputs.ResearchProjects.Missing(change.Profile, runtime.completedResearch) != null)
                    throw new InvalidDataException(ResearchNeededReason);
                monsterChanges.Add(new MonsterDraftIntent { Operation = MonsterDraftOperation.ChangeClass, AssignmentId = change.AssignmentId,
                    ExpectedOptionId = change.OptionId, ExpectedLevel = change.Level, NewProfile = change.Profile,
                    ExpectedProfile = string.IsNullOrEmpty(change.FromProfile) ? null : change.FromProfile });
            }
            workingCorridor = PhaseFiveSaveContracts.Canonicalize(workingCorridor);
            if (!PhaseFiveSaveContracts.Validate(workingCorridor, knowledge, candidate, context.Production, inputs.Configuration,
                context.Limits.Spatial, permission)) throw new InvalidDataException(Invalid);
            var footprints = new Dictionary<string, IReadOnlyList<FineCell>>(StringComparer.Ordinal);
            Validate(candidate, workingCorridor, permission, placements, context, footprints);
            var economy = inputs.Economy.At(runtime.completedResearch);
            var quote = StructuralEconomyService.PreviewFinalContentDraft(before, candidate, investment,
                Array.Empty<string>(), runtime.structureRuntime.ManaReserve, economy, pricing,
                trapRetirements: trapRetirements.Count == 0 ? null : trapRetirements.ToArray(), apparatus: apparatus,
                existingCorridor: corridors, finalCorridor: workingCorridor);
            if (!quote.IsAffordable && quote.Reason != StructuralEconomyService.InsufficientReason) throw new InvalidDataException(quote.Reason);
            string reason = MonsterDraftEconomy.Apply(before, monsters, candidate, monsterChanges, inputs.Monsters, pricing,
                id => mayStillMeet?.Invoke(id) == true,
                out var continuity, out var progression, out var retirement);
            if (reason != null) throw new InvalidDataException(reason);
            // What was bought in this draft and is given up in it was never paid for, so all of it comes back.
            foreach (var retired in monsterChanges.Where(item => item.Operation == MonsterDraftOperation.Retire && drafted?.Contains(item.AssignmentId) == true))
            {
                var record = monsters.Records.Single(item => item.AssignmentId == retired.AssignmentId);
                if (!record.Investment.TryPaidAmounts(record.Level, out decimal acquired, out decimal advanced)) throw new InvalidDataException(Invalid);
                retirement += (double)(acquired + advanced) - inputs.Progression.RetirementRefund(record.Investment);
            }
            quote.MonsterProgressionCost = progression;
            quote.MonsterRetirementCredit = retirement;
            quote.Cost += progression; quote.GrossCost += progression; quote.Refund += retirement;
            quote.UsesNetSettlement |= retirement > 0;
            quote.RequiredReserveBefore = MonsterContinuity.RequiredReserve(before, inputs.Monsters, monsters);
            quote.RequiredReserveAfter = MonsterContinuity.RequiredReserve(candidate, inputs.Monsters, continuity);
            StructuralEconomyService.RefreshBalance(quote, runtime.structureRuntime.ManaReserve, economy);
            if (!quote.IsAffordable) throw new InvalidDataException(quote.Reason);
            return new Effect(candidate, quote, workingCorridor, apparatus.Reconcile(candidate, workingCorridor, quote.TrapPayments),
                continuity, Canonical(placements.Values), footprints);

            (string Key, TileCoordinate Tile) ResolveDestination(FineDraftLocation placement)
            {
                var floor = candidate.Floors.Single(item => item.FloorInstanceId == intent.FloorInstanceId);
                var edge = floor.Layout.Edges.SingleOrDefault(item => item.EdgeId == placement.EdgeId);
                if (edge == null) throw new InvalidDataException(CorridorContentMutationService.InvalidTargetReason);
                var projection = Project(floor, context);
                var address = projection.AtPassage(placement.EdgeId, placement.Segment, new FineCell(placement.X, placement.Y));
                if (address.Lineage != placement.EdgeLineage) throw new InvalidDataException(TransactionalDungeonDraft.StaleReason);
                return (edge.Classification == RouteClassification.Optional ? edge.OptionalBranchId : edge.EdgeId,
                    projection.SegmentTile(address));
            }

            void Return(string assignment, string floorId)
            {
                if (!placements.TryGetValue(assignment, out var prior) || prior.InCustody || prior.FloorInstanceId != floorId)
                    throw new InvalidDataException(TransactionalDungeonDraft.StaleReason);
                if (prior.Segment.HasValue)
                    Require(CorridorContentMutationService.Unassign(candidate, workingCorridor, assignment, context.FineRemovalPolicy));
                else ApplyMutation(DetachedCanonicalMutationRequest.Unassign(assignment, floorId));
                placements[assignment] = prior.ReturnToCustody();
            }

            void Redeploy(string assignment, FineDraftLocation location)
            {
                if (!placements.TryGetValue(assignment, out var prior) || !prior.InCustody)
                    throw new InvalidDataException(TransactionalDungeonDraft.StaleReason);
                if (location.Segment >= 0)
                {
                    var destination = ResolveDestination(location);
                    Require(CorridorContentMutationService.Redeploy(candidate, workingCorridor, assignment,
                        intent.FloorInstanceId, destination.Key, destination.Tile, context.Production, permission));
                }
                else ApplyMutation(DetachedCanonicalMutationRequest.Redeploy(assignment, location.RoomInstanceId,
                    intent.FloorInstanceId, DisplayTile(location)));
                placements[assignment] = new Placement(assignment, intent.FloorInstanceId, location, prior.PaidMana);
            }

            // Monsters and traps can be given up from their place or from storage. Loot is only stored, as in the current game.
            void Retire(FineRetirement retired)
            {
                if (!placements.TryGetValue(retired.AssignmentId, out var prior) || !prior.InCustody && prior.FloorInstanceId != intent.FloorInstanceId)
                    throw new InvalidDataException(TransactionalDungeonDraft.StaleReason);
                var floor = candidate.Floors.Single(item => item.FloorInstanceId == prior.FloorInstanceId);
                var contents = candidate.LifecycleAndOwnership.ReturnedContents;
                var (category, option) = prior.InCustody
                    ? contents.Where(item => item.AssignmentId == retired.AssignmentId).Select(item => (item.CategoryId, item.OptionId)).Single()
                    : prior.Segment.HasValue
                        ? workingCorridor.Assignments.Where(item => item.AssignmentId == retired.AssignmentId).Select(item => (item.CategoryId, item.OptionId)).Single()
                        : floor.RoomContents.Assignments.Where(item => item.AssignmentId == retired.AssignmentId).Select(item => (item.CategoryId, item.OptionId)).Single();
                bool monster = category == MvpDungeonPlacementIds.MonsterCategoryId;
                if (option != retired.OptionId || !monster && category != MvpDungeonPlacementIds.TrapCategoryId || monster != retired.Level > 0)
                    throw new InvalidDataException(TransactionalDungeonDraft.StaleReason);
                if (prior.InCustody)
                    candidate.LifecycleAndOwnership.ReturnedContents = contents.Where(item => item.AssignmentId != retired.AssignmentId).ToArray();
                else if (prior.Segment.HasValue)
                    workingCorridor.Assignments = workingCorridor.Assignments.Where(item => item.AssignmentId != retired.AssignmentId).ToArray();
                else floor.RoomContents.Assignments = floor.RoomContents.Assignments.Where(item => item.AssignmentId != retired.AssignmentId).ToArray();
                placements.Remove(retired.AssignmentId);
                if (monster) monsterChanges.Add(new MonsterDraftIntent { Operation = MonsterDraftOperation.Retire,
                    AssignmentId = retired.AssignmentId, ExpectedOptionId = option, ExpectedLevel = retired.Level });
                else trapRetirements.Add(retired.AssignmentId);
            }

            void Require(string reason)
            {
                if (reason != null) throw new InvalidDataException(reason);
            }

            void ApplyMutation(DetachedCanonicalMutationRequest request)
            {
                var edited = DetachedCanonicalSpatialMutation.Prepare(candidate, request, context.Production,
                    context.Compatibility, inputs.Configuration, context.Limits, context.FineRemovalPolicy,
                    PhaseFiveSaveContracts.Canonicalize(workingCorridor), knowledge,
                    runtime.completedResearch, null, context.RoomContentOccupancy, inputs.TrapPermission(runtime.completedResearch),
                    nativeRoomPlacement: true);
                if (!edited.IsSuccess) throw new InvalidDataException(edited.Reason);
                candidate = edited.State;
            }
        }

        // The dungeon that a finished building draft leaves. Contents go with their rooms. What stood in a removed room or was
        // taken out of a changed hallway is in storage now, and everything keeps the price that was paid for it. The room
        // contents that follow in the same draft may still clear a way, so that is checked at the end, by Obstacle.
        internal static Effect Build(DungeonDraftFinalState final, TrapApparatusState apparatus, IReadOnlyList<Placement> prior,
            CompletedResearchState completed, DetachedCurrentTargetValidationContext context)
        {
            if (!final.Quote.IsAffordable)
                throw new InvalidDataException(final.Quote.Reason) { Data = { [FineNativeBootstrap.CostKey] = final.Quote.Cost } };
            var stored = final.Spatial.LifecycleAndOwnership.ReturnedContents.Select(item => item.AssignmentId).ToHashSet(StringComparer.Ordinal);
            var standing = final.Spatial.Floors.SelectMany(floor => floor.RoomContents.Assignments).Select(item => item.AssignmentId)
                .Concat(final.Corridor.Assignments.Select(item => item.AssignmentId)).ToHashSet(StringComparer.Ordinal);
            var placements = prior.Where(item => stored.Contains(item.AssignmentId) || standing.Contains(item.AssignmentId))
                .ToDictionary(item => item.AssignmentId, item => stored.Contains(item.AssignmentId) && !item.InCustody ? item.ReturnToCustody() : item,
                    StringComparer.Ordinal);
            var permission = context.RecoveryInputs.TrapPermission(completed);
            if (!PhaseFiveSaveContracts.Validate(final.Corridor, final.Knowledge, final.Spatial, context.Production, context.RecoveryInputs.Configuration,
                context.Limits.Spatial, permission)) throw new InvalidDataException(Invalid);
            var footprints = new Dictionary<string, IReadOnlyList<FineCell>>(StringComparer.Ordinal);
            Validate(final.Spatial, final.Corridor, permission, placements, context, footprints, lootAccess: false);
            return new Effect(final.Spatial, final.Quote, final.Corridor, apparatus.Reconcile(final.Spatial, final.Corridor, final.Quote.TrapPayments),
                final.Monsters, Canonical(placements.Values), footprints) { Knowledge = final.Knowledge };
        }

        /// <summary>Why adventurers could not use a changed floor: loot that nobody can reach, or a closed way. Null when they can.</summary>
        internal static string Obstacle(DetachedCanonicalSpatialSaveState before, IReadOnlyDictionary<string, IReadOnlyList<FineCell>> beforeCells,
            CorridorContentAuthority beforeCorridors, Effect after, IEnumerable<string> floors, CompletedResearchState completed,
            DetachedCurrentTargetValidationContext context)
        {
            try
            {
                Validate(after.Spatial, after.Corridors, context.RecoveryInputs.TrapPermission(completed),
                    after.Placements.ToDictionary(item => item.AssignmentId, StringComparer.Ordinal), context,
                    new Dictionary<string, IReadOnlyList<FineCell>>(StringComparer.Ordinal));
                foreach (string floor in floors) RequireOpenWay(before, beforeCells, beforeCorridors, after, floor, context);
                return null;
            }
            catch (InvalidDataException error) { return error.Message; }
        }

        private static TileCoordinate DisplayTile(FineDraftLocation location) =>
            FineProjection.StructuralTile(new FineCell(location.X, location.Y));

        private static FineFloorProjection Project(SavedSpatialFloor floor, DetachedCurrentTargetValidationContext context) =>
            new FineFloorProjection(floor, context.Production.Catalog,
                new SpatialValidationWorkloadLimits(context.Limits.Spatial.MaximumMaterializedTiles), Array.Empty<FineCell>());

        private static void Validate(DetachedCanonicalSpatialSaveState spatial, CorridorContentAuthority corridors,
            CorridorTrapPermission? permission, IReadOnlyDictionary<string, Placement> placements,
            DetachedCurrentTargetValidationContext context, Dictionary<string, IReadOnlyList<FineCell>> footprints,
            bool lootAccess = true)
        {
            var manifest = JsonUtility.FromJson<FineDetachedForeground.Manifest>(Encoding.UTF8.GetString(context.GetFineManifest()));
            var catalog = context.Production.Catalog;
            var returned = spatial.LifecycleAndOwnership.ReturnedContents;
            if (spatial.Floors.Sum(floor => floor.RoomContents.Assignments.Length) + returned.Length + corridors.Assignments.Length != placements.Count ||
                returned.Any(item => !placements.TryGetValue(item.AssignmentId, out var record) || !record.InCustody))
                throw new InvalidDataException(Invalid);
            foreach (var floor in spatial.Floors)
            {
                // A bought floor without any room yet has no route to project and holds no content.
                if (floor.ActivationState == FloorActivationState.Inactive && floor.Layout.Rooms.Length == 0 &&
                    floor.RoomContents.Assignments.Length == 0 &&
                    corridors.Assignments.All(item => item.FloorInstanceId != floor.FloorInstanceId)) continue;
                var projection = Project(floor, context);
                var geometry = projection.Geometry;
                var loot = new List<HashSet<FineCell>>();
                foreach (var grouping in floor.RoomContents.Assignments.GroupBy(item => item.RoomInstanceId))
                {
                    var room = floor.Layout.Rooms.Single(value => value.RoomInstanceId == grouping.Key);
                    var footprint = catalog.Rooms.Single(value => value.RoomDefinitionId == room.RoomDefinitionId).GrossFootprint;
                    int roomWidth = checked(footprint.Width * FineProjection.Scale);
                    int roomHeight = checked(footprint.Height * FineProjection.Scale);
                    var budget = manifest.Rows.Single(row => row.Kind == "Room" && row.Id == room.RoomDefinitionId).Values;
                    var weights = new Dictionary<FineCategory, int> {
                        { FineCategory.Monster, budget[0] }, { FineCategory.Trap, budget[1] }, { FineCategory.Loot, budget[2] }
                    };
                    var fixtures = new List<(FineCategory Category, int Weight, FineCell[] Mask)>();
                    var eligible = new HashSet<FineCell>();
                    foreach (var assignment in grouping)
                    {
                        if (!placements.TryGetValue(assignment.AssignmentId, out var address) || address.InCustody ||
                            address.FloorInstanceId != floor.FloorInstanceId || address.RoomInstanceId != room.RoomInstanceId ||
                            !assignment.RoomLocalPosition.Equals(FineProjection.StructuralTile(address.Local)))
                            throw new InvalidDataException(Invalid);
                        var category = assignment.CategoryId switch {
                            MvpDungeonPlacementIds.MonsterCategoryId => FineCategory.Monster,
                            MvpDungeonPlacementIds.TrapCategoryId => FineCategory.Trap,
                            MvpDungeonPlacementIds.LootNodeCategoryId => FineCategory.Loot,
                            _ => throw new InvalidDataException(Invalid)
                        };
                        var shape = manifest.Rows.Single(row => row.Id == assignment.OptionId && row.Kind == category.ToString()).Values;
                        RequireInside(address.Local, shape[1], shape[2], address.Orientation, roomWidth, roomHeight);
                        var cells = InRoom(shape, address, footprint, room);
                        var mask = new HashSet<FineCell>(cells);
                        if (!geometry.ContainsStationBody("room:" + room.RoomInstanceId, mask) || !geometry.FitsCells(mask))
                            throw new InvalidDataException(BlockedReason);
                        eligible.UnionWith(mask);
                        footprints.Add(assignment.AssignmentId, Array.AsReadOnly(cells));
                        fixtures.Add((category, shape[0], cells));
                        if (category == FineCategory.Loot) loot.Add(mask);
                    }
                    var error = FinePlacement.ValidateRoom(fixtures, weights, eligible);
                    if (error != null) throw new InvalidDataException(error);
                }
                foreach (var edge in corridors.Assignments.Where(item => item.FloorInstanceId == floor.FloorInstanceId).GroupBy(item => item.EdgeId))
                {
                    var fixtures = new List<(FineFloorProjection.PassageAddress Address, FineCategory Category, FineMask Mask)>();
                    foreach (var item in edge)
                    {
                        if (!placements.TryGetValue(item.AssignmentId, out var location) || location.InCustody ||
                            location.FloorInstanceId != floor.FloorInstanceId || location.EdgeId != item.EdgeId || !location.Segment.HasValue)
                            throw new InvalidDataException(Invalid);
                        var category = item.CategoryId == MvpDungeonPlacementIds.TrapCategoryId ? FineCategory.Trap : FineCategory.Loot;
                        var shape = manifest.Rows.Single(row => row.Id == item.OptionId && row.Kind == category.ToString()).Values;
                        RequireInside(location.Local, shape[1], shape[2], location.Orientation, FineProjection.Scale, FineProjection.Scale);
                        var address = projection.AtPassage(item.EdgeId, location.Segment.Value, location.Local);
                        if (address.Lineage != location.EdgeLineage || !projection.SegmentTile(address).Equals(item.Tile))
                            throw new InvalidDataException(Invalid);
                        var mask = new FineMask(Rectangle(shape[1], shape[2]).Select(cell =>
                            FineProjection.Rotate(cell, shape[1], shape[2], location.Orientation)));
                        footprints.Add(item.AssignmentId, Array.AsReadOnly(mask.At(address.Offset)
                            .Select(cell => projection.ToPassageCell(edge.Key, address.Segment, cell)).ToArray()));
                        fixtures.Add((address, category, mask));
                    }
                    if (!projection.ValidateCorridorFixtures(edge.Key, permission.GetValueOrDefault(), fixtures))
                        throw new InvalidDataException(BlockedReason);
                    foreach (var fixture in fixtures.Where(item => item.Category == FineCategory.Loot))
                        loot.Add(new HashSet<FineCell>(fixture.Mask.At(fixture.Address.Offset).Select(cell =>
                            projection.ToPassageCell(edge.Key, fixture.Address.Segment, cell))));
                }
                if (lootAccess) RequireLootAccess(floor, catalog, geometry, manifest, loot);
            }
        }

        private static void RequireLootAccess(SavedSpatialFloor floor, SpatialContentCatalog catalog,
            FineFloorGeometry geometry, FineDetachedForeground.Manifest manifest, IReadOnlyCollection<HashSet<FineCell>> loot)
        {
            if (loot.Count == 0) return;
            foreach (var (body, entry) in Arrivals(floor, catalog, geometry, manifest))
            {
                foreach (var fixture in loot)
                {
                    var occupied = new HashSet<FineCell>(loot.Where(other => !ReferenceEquals(other, fixture)).SelectMany(mask => mask));
                    if (FinePlacement.FindAccess(geometry, body, entry, fixture, occupied, geometry.MaximumPoseStates) != FineAccess.Reachable)
                        throw new InvalidDataException(LootUnreachableReason);
                }
            }
        }

        // Each size of adventurer body, and the place where it enters the floor.
        private static IEnumerable<(FineMask Body, FineCell Entry)> Arrivals(SavedSpatialFloor floor, SpatialContentCatalog catalog,
            FineFloorGeometry geometry, FineDetachedForeground.Manifest manifest)
        {
            var entrance = floor.FixedStructures.Single(item => item.Kind == FixedSpatialStructureKind.Entrance);
            var footprint = catalog.FixedStructures.Single(item => item.StructureDefinitionId == entrance.FixedStructureDefinitionId).GrossFootprint;
            int width = checked(footprint.Width * FineProjection.Scale);
            int height = checked(footprint.Height * FineProjection.Scale);
            var starts = Rectangle(width, height).Select(cell => FineProjection.ToFloor(cell, width, height,
                entrance.Anchor, entrance.Orientation)).OrderBy(cell => cell).ToArray();
            foreach (var size in manifest.Rows.Where(row => row.Kind == "Actor" && row.Id.StartsWith("adventurer.class.", StringComparison.Ordinal))
                .Select(row => (Width: row.Values[0], Height: row.Values[1])).Distinct())
            {
                var body = new FineMask(Rectangle(size.Width, size.Height));
                yield return (body, starts.First(cell => geometry.Fits(body, cell) &&
                    body.At(cell).All(point => geometry.Region(point) == geometry.EntranceRegion)));
            }
        }

        // Review 2, A1 rule 1. After a change adventurers must still be able to walk from the entrance through each room to the
        // exit past the loot, and to step completely into each room past the monsters at their posts. Otherwise a party would
        // stay forever. What was closed before the change does not refuse it: an older save opens, and its player can clear the
        // way one item at a time.
        internal static void RequireOpenWay(DetachedCanonicalSpatialSaveState before,
            IReadOnlyDictionary<string, IReadOnlyList<FineCell>> beforeCells, CorridorContentAuthority beforeCorridors, Effect after,
            string floorId, DetachedCurrentTargetValidationContext context)
        {
            var closed = Closed(after.Spatial, after.Corridors, after.Footprints, floorId, context);
            if (closed.Count == 0) return;
            closed.ExceptWith(Closed(before, beforeCorridors, beforeCells, floorId, context));
            if (closed.Count != 0)
                throw new InvalidDataException(closed.Any(item => item.Monsters == false) ? WayClosedReason : RoomClosedReason);
        }

        /// <summary>Whether a layout keeps every way open that was open before, as far as the contents of rooms tell. Traps and loot
        /// in hallways are left to the full check.</summary>
        internal static bool KeepsWay(DetachedCanonicalSpatialSaveState before, DetachedCanonicalSpatialSaveState after,
            IReadOnlyCollection<Placement> placements, string floorId, DetachedCurrentTargetValidationContext context)
        {
            var closed = Closed(after, null, WithRooms(after, placements, context), floorId, context);
            if (closed.Count > 0) closed.ExceptWith(Closed(before, null, WithRooms(before, placements, context), floorId, context));
            return closed.Count == 0;
        }

        private static FineCell[] InRoom(int[] shape, Placement address, RectangularFootprintDefinition footprint, RoomSpatialInstance room) =>
            Rectangle(shape[1], shape[2]).Select(cell => FineProjection.Rotate(cell, shape[1], shape[2], address.Orientation))
                .Select(offset => FineProjection.ToFloor(address.Local.Offset(offset.X, offset.Y), checked(footprint.Width * FineProjection.Scale),
                    checked(footprint.Height * FineProjection.Scale), room.Anchor, room.Orientation)).ToArray();

        /// <summary>Where the contents of the rooms stand while building is unfinished: they go with their rooms.</summary>
        internal static IReadOnlyDictionary<string, IReadOnlyList<FineCell>> WithRooms(DetachedCanonicalSpatialSaveState spatial,
            IEnumerable<Placement> placements, DetachedCurrentTargetValidationContext context)
        {
            var addresses = placements.Where(item => !item.InCustody).ToDictionary(item => item.AssignmentId, StringComparer.Ordinal);
            var manifest = JsonUtility.FromJson<FineDetachedForeground.Manifest>(Encoding.UTF8.GetString(context.GetFineManifest()));
            var cells = new Dictionary<string, IReadOnlyList<FineCell>>(StringComparer.Ordinal);
            foreach (var floor in spatial.Floors)
                foreach (var assignment in floor.RoomContents.Assignments)
                {
                    if (!addresses.TryGetValue(assignment.AssignmentId, out var address) || address.RoomInstanceId != assignment.RoomInstanceId) continue;
                    var room = floor.Layout.Rooms.Single(value => value.RoomInstanceId == assignment.RoomInstanceId);
                    cells.Add(assignment.AssignmentId, Array.AsReadOnly(InRoom(manifest.Rows.Single(row => row.Id == assignment.OptionId &&
                        (row.Kind == nameof(FineCategory.Monster) || row.Kind == nameof(FineCategory.Trap) || row.Kind == nameof(FineCategory.Loot))).Values,
                        address, context.Production.Catalog.Rooms.Single(value => value.RoomDefinitionId == room.RoomDefinitionId).GrossFootprint, room)));
                }
            return cells;
        }

        // The regions of a floor that a body cannot stand in completely: because of the loot, or because of the room's monsters.
        private static HashSet<(string Region, bool Monsters)> Closed(DetachedCanonicalSpatialSaveState spatial, CorridorContentAuthority corridors,
            IReadOnlyDictionary<string, IReadOnlyList<FineCell>> footprints, string floorId, DetachedCurrentTargetValidationContext context)
        {
            var closed = new HashSet<(string, bool)>();
            var floor = spatial.Floors.Single(item => item.FloorInstanceId == floorId);
            if (footprints == null || floor.Layout.Rooms.Length == 0) return closed;
            var manifest = JsonUtility.FromJson<FineDetachedForeground.Manifest>(Encoding.UTF8.GetString(context.GetFineManifest()));
            var geometry = Project(floor, context).Geometry;
            IEnumerable<FineCell> Cells(IEnumerable<string> assignments) => assignments.SelectMany(id => footprints[id]);
            var loot = new HashSet<FineCell>(Cells(floor.RoomContents.Assignments
                .Where(item => item.CategoryId == MvpDungeonPlacementIds.LootNodeCategoryId).Select(item => item.AssignmentId)
                .Concat((corridors?.Assignments ?? Array.Empty<CorridorContentAssignment>()).Where(item => item.FloorInstanceId == floorId &&
                    item.CategoryId == MvpDungeonPlacementIds.LootNodeCategoryId).Select(item => item.AssignmentId))));
            var rooms = floor.Layout.Rooms.Select(room => "room:" + room.RoomInstanceId).ToArray();
            string exit = "fixed:" + floor.FixedStructures.Single(item => item.Kind == FixedSpatialStructureKind.CompletionTerminal).FixedStructureInstanceId;
            foreach (var (body, entry) in Arrivals(floor, context.Production.Catalog, geometry, manifest))
            {
                foreach (string region in FinePlacement.FindUnenterable(geometry, body, entry, loot, rooms.Append(exit), geometry.MaximumPoseStates))
                    closed.Add((region, false));
                foreach (var monsters in floor.RoomContents.Assignments.Where(item => item.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId)
                    .GroupBy(item => "room:" + item.RoomInstanceId))
                {
                    var occupied = new HashSet<FineCell>(loot.Concat(Cells(monsters.Select(item => item.AssignmentId))));
                    foreach (string region in FinePlacement.FindUnenterable(geometry, body, entry, occupied, new[] { monsters.Key }, geometry.MaximumPoseStates))
                        closed.Add((region, true));
                }
            }
            return closed;
        }

        // The whole oriented footprint must lie inside its fine frame (the room, or one
        // 5x5 passage segment) before any cell is rotated or projected. Exact fits pass.
        internal static bool FitsFrame(FineCell anchor, int width, int height, CardinalOrientation orientation,
            int frameWidth, int frameHeight)
        {
            if (width <= 0 || height <= 0 || frameWidth <= 0 || frameHeight <= 0 ||
                (int)orientation < 0 || (int)orientation > 3 || anchor.X < 0 || anchor.Y < 0) return false;
            bool swapped = orientation == CardinalOrientation.Ninety || orientation == CardinalOrientation.TwoSeventy;
            return (long)anchor.X + (swapped ? height : width) <= frameWidth &&
                (long)anchor.Y + (swapped ? width : height) <= frameHeight;
        }

        private static void RequireInside(FineCell anchor, int width, int height, CardinalOrientation orientation,
            int frameWidth, int frameHeight)
        {
            if (!FitsFrame(anchor, width, height, orientation, frameWidth, frameHeight))
                throw new InvalidDataException(OutsideBoundsReason);
        }

        private static IEnumerable<FineCell> Rectangle(int width, int height) =>
            from y in Enumerable.Range(0, height) from x in Enumerable.Range(0, width) select new FineCell(x, y);

        private static readonly string[] RoomShape =
            { "AssignmentId", "FloorInstanceId", "RoomInstanceId", "X", "Y", "QuarterTurns", "PaidMana" };
        private static readonly string[] EdgeShape =
            { "AssignmentId", "FloorInstanceId", "RoomInstanceId", "EdgeId", "EdgeLineage", "Segment", "X", "Y", "QuarterTurns", "PaidMana" };

        // Restore a confirmed placement record against its independently validated
        // canonical spatial and corridor owners. Read side only: this confers no
        // payment, apparatus, continuity or publication authority, and has no side effects.
        internal static Placement[] RestoreRoot(byte[] bytes, SpatialSerializedInputLimits limits,
            DetachedCanonicalSpatialSaveState spatial, CorridorContentAuthority corridors, CorridorTrapPermission? permission,
            DetachedCurrentTargetValidationContext context, out IReadOnlyDictionary<string, IReadOnlyList<FineCell>> footprints)
        {
            footprints = null;
            var placements = ReadRoot(bytes, limits);
            if (spatial == null || corridors == null || context == null ||
                !CanonicalSpatialSaveContracts.TryCanonicalize(spatial, context.Limits.Spatial, out var canonical))
                throw new InvalidDataException(Invalid);
            var cells = new Dictionary<string, IReadOnlyList<FineCell>>(StringComparer.Ordinal);
            try
            {
                Validate(canonical, PhaseFiveSaveContracts.Canonicalize(corridors), permission,
                    placements.ToDictionary(item => item.AssignmentId, StringComparer.Ordinal), context, cells);
            }
            catch (InvalidDataException) { throw; }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException ||
                exception is IndexOutOfRangeException || exception is KeyNotFoundException || exception is NullReferenceException ||
                exception is OverflowException)
            {
                throw new InvalidDataException(Invalid);
            }
            footprints = new System.Collections.ObjectModel.ReadOnlyDictionary<string, IReadOnlyList<FineCell>>(cells);
            return placements;
        }

        // Schema-24 canonical order (owner decision on root format revision 3, 2026-12-18): floor id first,
        // then assignment id, both ordinal. Each floor's placements are then contiguous, so the root's
        // primary segmentation splits the list by floor byte for byte. An assignment keeps its id when it
        // moves to another floor; ordering by its current floor id keeps the list grouped regardless.
        internal static Placement[] Canonical(IEnumerable<Placement> placements) =>
            placements.OrderBy(item => item.FloorInstanceId, StringComparer.Ordinal)
                .ThenBy(item => item.AssignmentId, StringComparer.Ordinal).ToArray();

        private static int Compare(string floorA, string assignmentA, string floorB, string assignmentB)
        {
            int floor = string.CompareOrdinal(floorA, floorB);
            return floor != 0 ? floor : string.CompareOrdinal(assignmentA, assignmentB);
        }

        // Decode exactly the canonical bytes Write produces: canonical (floor, assignment) order,
        // fixed field order per room or directed-edge shape, and byte-identical re-encoding.
        internal static Placement[] ReadRoot(byte[] bytes, SpatialSerializedInputLimits limits)
        {
            if (!limits.IsValid || bytes == null) throw new InvalidDataException(Invalid);
            var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
            if (!ContractJson.TryParse(bytes, limits, issues, out var root) || root.Kind != ContractJsonKind.Array ||
                root.Items.Count > limits.MaximumCollectionRecords)
                throw new InvalidDataException(Invalid);
            var placements = new Placement[root.Items.Count];
            for (int index = 0; index < placements.Length; index++)
            {
                var item = root.Items[index];
                if (item.Kind != ContractJsonKind.Object || item.Fields.Count < RoomShape.Length) throw new InvalidDataException(Invalid);
                bool edge = item.Fields[3].Key == "EdgeId";
                bool custody = item.Fields[item.Fields.Count - 1].Key == "InCustody";
                var shape = (edge ? EdgeShape : RoomShape).Concat(custody ? new[] { "InCustody" } : Array.Empty<string>()).ToArray();
                if (!ContractJson.ValidateShape(item, shape, issues) ||
                    !ContractJson.String(item.Fields[0].Value, out string assignment) || string.IsNullOrWhiteSpace(assignment) ||
                    !ContractJson.String(item.Fields[1].Value, out string floor) || string.IsNullOrWhiteSpace(floor) ||
                    !ContractJson.String(item.Fields[2].Value, out string room))
                    throw new InvalidDataException(Invalid);
                int at = edge ? 6 : 3;
                var location = new FineDraftLocation { RoomInstanceId = edge ? null : room, Segment = -1 };
                if (edge && (room.Length != 0 ||
                    !ContractJson.String(item.Fields[3].Value, out location.EdgeId) ||
                    !ContractJson.String(item.Fields[4].Value, out location.EdgeLineage) ||
                    !ContractJson.Int(item.Fields[5].Value, out location.Segment)))
                    throw new InvalidDataException(Invalid);
                if (!ContractJson.Int(item.Fields[at].Value, out location.X) ||
                    !ContractJson.Int(item.Fields[at + 1].Value, out location.Y) ||
                    !ContractJson.Int(item.Fields[at + 2].Value, out location.QuarterTurns) ||
                    !location.HasExactPayload || !ContractJson.Double(item.Fields[at + 3].Value, out double paid) || BitConverter.DoubleToInt64Bits(paid) < 0 ||
                    custody && (item.Fields[at + 4].Value.Kind != ContractJsonKind.Boolean || item.Fields[at + 4].Value.Text != "true") ||
                    index > 0 && Compare(placements[index - 1].FloorInstanceId, placements[index - 1].AssignmentId,
                        floor, assignment) >= 0)
                    throw new InvalidDataException(Invalid);
                var placement = new Placement(assignment, floor, location, paid);
                placements[index] = custody ? placement.ReturnToCustody() : placement;
            }
            byte[] canonical;
            try
            {
                var writer = new ContractJsonWriter(limits);
                Write(writer, placements);
                canonical = writer.Finish();
            }
            catch (ContractJsonBudgetException) { throw new InvalidDataException(Invalid); }
            if (!bytes.AsSpan().SequenceEqual(canonical)) throw new InvalidDataException(Invalid);
            return placements;
        }

        internal static void Write(ContractJsonWriter writer, IEnumerable<Placement> placements)
        {
            writer.Node(); writer.Token("[");
            bool first = true;
            foreach (var item in placements)
            {
                if (!first) writer.Token(",");
                first = false;
                writer.Node(); writer.Token("{\"AssignmentId\":"); writer.String(item.AssignmentId);
                writer.Token(",\"FloorInstanceId\":"); writer.String(item.FloorInstanceId);
                writer.Token(",\"RoomInstanceId\":"); writer.String(item.RoomInstanceId);
                if (item.Segment.HasValue)
                {
                    writer.Token(",\"EdgeId\":"); writer.String(item.EdgeId);
                    writer.Token(",\"EdgeLineage\":"); writer.String(item.EdgeLineage);
                    writer.Token(",\"Segment\":"); writer.Token(item.Segment.Value.ToString(CultureInfo.InvariantCulture));
                }
                writer.Token(",\"X\":"); writer.Token(item.Local.X.ToString(CultureInfo.InvariantCulture));
                writer.Token(",\"Y\":"); writer.Token(item.Local.Y.ToString(CultureInfo.InvariantCulture));
                writer.Token(",\"QuarterTurns\":"); writer.Token(((int)item.Orientation).ToString(CultureInfo.InvariantCulture));
                writer.Token(",\"PaidMana\":"); writer.Number(item.PaidMana);
                if (item.InCustody) { writer.Token(",\"InCustody\":"); writer.Node(); writer.Token("true"); }
                writer.Token("}");
            }
            writer.Token("]");
        }
    }
}
