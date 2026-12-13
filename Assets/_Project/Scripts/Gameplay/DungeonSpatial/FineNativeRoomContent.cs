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
        internal const string Owner = "fineRoomPlacements";
        internal static string RemovalIdentity(StructuralContentRemovalPolicySnapshot policy) =>
            policy == null ? null : SpatialContractSha256.Compute(Encoding.UTF8.GetBytes(JsonUtility.ToJson(policy.Value)));

        internal sealed class Placement
        {
            internal readonly string AssignmentId, FloorInstanceId, RoomInstanceId;
            internal readonly FineCell Local;
            internal readonly CardinalOrientation Orientation;
            internal readonly double PaidMana;
            internal readonly bool InCustody;

            internal Placement(string assignmentId, string floorId, FineDraftLocation location, double paid)
            {
                AssignmentId = assignmentId; FloorInstanceId = floorId; RoomInstanceId = location.RoomInstanceId;
                Local = new FineCell(location.X, location.Y);
                Orientation = (CardinalOrientation)location.QuarterTurns;
                PaidMana = paid;
            }

            private Placement(Placement previous)
            {
                AssignmentId = previous.AssignmentId; FloorInstanceId = previous.FloorInstanceId;
                RoomInstanceId = previous.RoomInstanceId; Local = previous.Local; Orientation = previous.Orientation;
                PaidMana = previous.PaidMana; InCustody = true;
            }

            internal Placement ReturnToCustody() => new Placement(this);

            internal bool Matches(FineDraftLocation location) => RoomInstanceId == location.RoomInstanceId &&
                Local.X == location.X && Local.Y == location.Y && (int)Orientation == location.QuarterTurns;
        }

        internal sealed class Effect
        {
            internal readonly DetachedCanonicalSpatialSaveState Spatial;
            internal readonly StructuralInvestmentRecord[] Investment;
            internal readonly TrapApparatusState Apparatus;
            internal readonly MonsterContinuityState Continuity;
            internal readonly Placement[] Placements;
            internal readonly double Mana;

            internal Effect(DetachedCanonicalSpatialSaveState spatial, StructuralEconomyPreview quote,
                TrapApparatusState apparatus, MonsterContinuityState continuity, Placement[] placements)
            {
                Spatial = spatial; Investment = quote.Investment; Apparatus = apparatus;
                Continuity = continuity; Placements = placements; Mana = quote.ResultingMana;
            }
        }

        internal static Effect Apply(DetachedCanonicalSpatialSaveState before, StructuralInvestmentRecord[] investment,
            CorridorContentAuthority corridors, SharedBranchKnowledgeAuthority knowledge, TrapApparatusState apparatus,
            MonsterContinuityState monsters, IReadOnlyList<Placement> priorPlacements, SaveData runtime,
            FineRoomContentIntent intent, DetachedCurrentTargetValidationContext context)
        {
            var pricing = context.FineContentPricing;
            if (pricing == null || pricing.Identity != intent.PriceIdentity || !intent.HasExactPayload ||
                runtime.structureRuntime.PlacementLocked ||
                !CanonicalSpatialSaveContracts.TryCanonicalize(before, context.Limits.Spatial, out var candidate))
                throw new InvalidDataException(Invalid);
            var inputs = context.RecoveryInputs;
            var placements = priorPlacements.ToDictionary(item => item.AssignmentId, StringComparer.Ordinal);
            var custody = intent as FineRoomCustodyIntent;
            if (custody?.Returns.Length > 0 && RemovalIdentity(context.FineRemovalPolicy) != custody.RemovalIdentity)
                throw new InvalidDataException(StructuralContentRemovalPolicyAuthority.MissingOrUnresolvedReason);

            foreach (var returned in custody?.Returns ?? Array.Empty<string>())
            {
                if (!placements.TryGetValue(returned, out var prior) || prior.InCustody || prior.FloorInstanceId != intent.FloorInstanceId)
                    throw new InvalidDataException(TransactionalDungeonDraft.StaleReason);
                ApplyMutation(DetachedCanonicalMutationRequest.Unassign(returned, intent.FloorInstanceId));
                placements[returned] = prior.ReturnToCustody();
            }

            foreach (var edit in intent.Moves)
            {
                if (!placements.TryGetValue(edit.AssignmentId, out var prior) || prior.InCustody || prior.FloorInstanceId != intent.FloorInstanceId ||
                    !prior.Matches(edit.Source) || prior.Matches(edit.Destination))
                    throw new InvalidDataException(TransactionalDungeonDraft.StaleReason);
                var active = candidate.Floors.Single(floor => floor.FloorInstanceId == prior.FloorInstanceId)
                    .RoomContents.Assignments.Single(assignment => assignment.AssignmentId == prior.AssignmentId);
                active.RoomLocalPosition = DisplayTile(edit.Destination);
                placements[prior.AssignmentId] = new Placement(prior.AssignmentId, prior.FloorInstanceId, edit.Destination, prior.PaidMana);
            }
            foreach (var redeployed in custody?.Redeployments ?? Array.Empty<FineRoomRedeployment>())
            {
                if (!placements.TryGetValue(redeployed.AssignmentId, out var prior) || !prior.InCustody)
                    throw new InvalidDataException(TransactionalDungeonDraft.StaleReason);
                var location = redeployed.Location;
                ApplyMutation(DetachedCanonicalMutationRequest.Redeploy(redeployed.AssignmentId, location.RoomInstanceId,
                    intent.FloorInstanceId, DisplayTile(location)));
                placements[prior.AssignmentId] = new Placement(prior.AssignmentId, intent.FloorInstanceId, location, prior.PaidMana);
            }
            foreach (var purchase in intent.Purchases)
            {
                var floor = candidate.Floors.Single(value => value.FloorInstanceId == intent.FloorInstanceId);
                if (!pricing.TryPrice(purchase.CategoryId, purchase.OptionId, out double paid) ||
                    purchase.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId &&
                    !inputs.Progression.Combat.IsEnabledMonster(purchase.OptionId))
                    throw new InvalidDataException(Invalid);
                var request = DetachedCanonicalMutationRequest.Place(purchase.CategoryId, purchase.OptionId,
                    purchase.Location.RoomInstanceId, intent.FloorInstanceId, DisplayTile(purchase.Location));
                long sequence = floor.RoomContents.NextSequence;
                ApplyMutation(request);
                var assignment = candidate.Floors.Single(value => value.FloorInstanceId == floor.FloorInstanceId)
                    .RoomContents.Assignments.Single(value => value.Sequence == sequence);
                placements.Add(assignment.AssignmentId, new Placement(assignment.AssignmentId, intent.FloorInstanceId, purchase.Location, paid));
            }
            Validate(candidate, placements, context);
            var quote = StructuralEconomyService.PreviewFinalContentDraft(before, candidate, investment,
                Array.Empty<string>(), runtime.structureRuntime.ManaReserve, inputs.Economy, pricing,
                existingCorridor: corridors, finalCorridor: corridors);
            if (!quote.IsAffordable) throw new InvalidDataException(quote.Reason);
            string reason = MonsterDraftEconomy.Apply(before, monsters, candidate, Array.Empty<MonsterDraftIntent>(),
                inputs.Monsters, pricing, _ => false, out var continuity, out var progression, out var retirement);
            if (reason != null || progression != 0 || retirement != 0) throw new InvalidDataException(reason ?? Invalid);
            quote.RequiredReserveBefore = MonsterContinuity.RequiredReserve(before, inputs.Monsters, monsters);
            quote.RequiredReserveAfter = MonsterContinuity.RequiredReserve(candidate, inputs.Monsters, continuity);
            StructuralEconomyService.RefreshBalance(quote, runtime.structureRuntime.ManaReserve, inputs.Economy);
            if (!quote.IsAffordable) throw new InvalidDataException(quote.Reason);
            return new Effect(candidate, quote, apparatus.Reconcile(candidate, corridors, quote.TrapPayments),
                continuity, placements.Values.OrderBy(item => item.AssignmentId, StringComparer.Ordinal).ToArray());

            void ApplyMutation(DetachedCanonicalMutationRequest request)
            {
                var edited = DetachedCanonicalSpatialMutation.Prepare(candidate, request, context.Production,
                    context.Compatibility, inputs.Configuration, context.Limits, context.FineRemovalPolicy, corridors, knowledge,
                    runtime.completedResearch, null, context.RoomContentOccupancy, inputs.TrapPermission(runtime.completedResearch),
                    nativeRoomPlacement: true);
                if (!edited.IsSuccess) throw new InvalidDataException(edited.Reason);
                candidate = edited.State;
            }
        }

        private static TileCoordinate DisplayTile(FineDraftLocation location) =>
            FineProjection.StructuralTile(new FineCell(location.X, location.Y));

        private static void Validate(DetachedCanonicalSpatialSaveState spatial, IReadOnlyDictionary<string, Placement> placements,
            DetachedCurrentTargetValidationContext context)
        {
            var manifest = JsonUtility.FromJson<FineDetachedForeground.Manifest>(Encoding.UTF8.GetString(context.GetFineManifest()));
            var catalog = context.Production.Catalog;
            var returned = spatial.LifecycleAndOwnership.ReturnedContents;
            if (spatial.Floors.Sum(floor => floor.RoomContents.Assignments.Length) + returned.Length != placements.Count ||
                returned.Any(item => !placements.TryGetValue(item.AssignmentId, out var record) || !record.InCustody))
                throw new InvalidDataException(Invalid);
            foreach (var floor in spatial.Floors)
            {
                var workload = new SpatialValidationWorkloadLimits(context.Limits.Spatial.MaximumMaterializedTiles);
                var geometry = new FineFloorProjection(floor, catalog, workload, Array.Empty<FineCell>()).Geometry;
                var loot = new List<HashSet<FineCell>>();
                foreach (var grouping in floor.RoomContents.Assignments.GroupBy(item => item.RoomInstanceId))
                {
                    var room = floor.Layout.Rooms.Single(value => value.RoomInstanceId == grouping.Key);
                    var footprint = catalog.Rooms.Single(value => value.RoomDefinitionId == room.RoomDefinitionId).GrossFootprint;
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
                        var cells = Rectangle(shape[1], shape[2]).Select(cell => FineProjection.Rotate(cell, shape[1], shape[2], address.Orientation))
                            .Select(offset => FineProjection.ToFloor(address.Local.Offset(offset.X, offset.Y),
                                checked(footprint.Width * FineProjection.Scale), checked(footprint.Height * FineProjection.Scale),
                                room.Anchor, room.Orientation)).ToArray();
                        var mask = new HashSet<FineCell>(cells);
                        if (!geometry.ContainsStationBody("room:" + room.RoomInstanceId, mask) || !geometry.FitsCells(mask))
                            throw new InvalidDataException(Invalid);
                        eligible.UnionWith(mask);
                        fixtures.Add((category, shape[0], cells));
                        if (category == FineCategory.Loot) loot.Add(mask);
                    }
                    var error = FinePlacement.ValidateRoom(fixtures, weights, eligible);
                    if (error != null) throw new InvalidDataException(error);
                }
                RequireLootAccess(floor, catalog, geometry, manifest, loot);
            }
        }

        private static void RequireLootAccess(SavedSpatialFloor floor, SpatialContentCatalog catalog,
            FineFloorGeometry geometry, FineDetachedForeground.Manifest manifest, IReadOnlyCollection<HashSet<FineCell>> loot)
        {
            if (loot.Count == 0) return;
            var entrance = floor.FixedStructures.Single(item => item.Kind == FixedSpatialStructureKind.Entrance);
            var footprint = catalog.FixedStructures.Single(item => item.StructureDefinitionId == entrance.FixedStructureDefinitionId).GrossFootprint;
            int width = checked(footprint.Width * FineProjection.Scale);
            int height = checked(footprint.Height * FineProjection.Scale);
            var starts = Rectangle(width, height).Select(cell => FineProjection.ToFloor(cell, width, height,
                entrance.Anchor, entrance.Orientation)).OrderBy(cell => cell).ToArray();
            var bodies = manifest.Rows.Where(row => row.Kind == "Actor" && row.Id.StartsWith("adventurer.class.", StringComparison.Ordinal))
                .Select(row => (Width: row.Values[0], Height: row.Values[1])).Distinct();
            foreach (var size in bodies)
            {
                var body = new FineMask(Rectangle(size.Width, size.Height));
                var entry = starts.First(cell => geometry.Fits(body, cell) &&
                    body.At(cell).All(point => geometry.Region(point) == geometry.EntranceRegion));
                foreach (var fixture in loot)
                {
                    var occupied = new HashSet<FineCell>(loot.Where(other => !ReferenceEquals(other, fixture)).SelectMany(mask => mask));
                    if (FinePlacement.FindAccess(geometry, body, entry, fixture, occupied, geometry.MaximumPoseStates) != FineAccess.Reachable)
                        throw new InvalidDataException(Invalid);
                }
            }
        }

        private static IEnumerable<FineCell> Rectangle(int width, int height) =>
            from y in Enumerable.Range(0, height) from x in Enumerable.Range(0, width) select new FineCell(x, y);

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
                writer.Token(",\"X\":"); writer.Token(item.Local.X.ToString(CultureInfo.InvariantCulture));
                writer.Token(",\"Y\":"); writer.Token(item.Local.Y.ToString(CultureInfo.InvariantCulture));
                writer.Token(",\"QuarterTurns\":"); writer.Token(((int)item.Orientation).ToString(CultureInfo.InvariantCulture));
                writer.Token(",\"PaidMana\":"); writer.Token(item.PaidMana.ToString("R", CultureInfo.InvariantCulture));
                if (item.InCustody) { writer.Token(",\"InCustody\":"); writer.Node(); writer.Token("true"); }
                writer.Token("}");
            }
            writer.Token("]");
        }
    }
}
