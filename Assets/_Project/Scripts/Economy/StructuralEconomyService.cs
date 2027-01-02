using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;

namespace DungeonBuilder.M0.Economy
{
    public sealed class StructuralEconomyPreview
    {
        public StructuralEditPreview Spatial { get; internal set; }
        public OptionalBranchEditPreview OptionalBranch { get; internal set; }
        public StructuralEditOperation Operation { get; internal set; }
        public double CurrentMana { get; internal set; }
        public double BaseCost { get; internal set; }
        public double Cost { get; internal set; }
        public double ContentAcquisitionCost { get; internal set; }
        public double TrapRetirementCredit { get; internal set; }
        public double MonsterProgressionCost { get; internal set; }
        public double MonsterRetirementCredit { get; internal set; }
        public int ContentAcquisitions { get; internal set; }
        public double GrossCost { get; internal set; }
        public double RetainedInvestment { get; internal set; }
        public double ReusedInvestment { get; internal set; }
        public double ForfeitedInvestment { get; internal set; }
        public double RefundBasis { get; internal set; }
        public double Refund { get; internal set; }
        public double CreditedRefund { get; internal set; }
        public double ResultingMana { get; internal set; }
        public long RequiredReserveBefore { get; internal set; }
        public long RequiredReserveAfter { get; internal set; }
        public string Reason { get; internal set; }
        public bool IsAffordable => Reason == null;
        internal StructuralInvestmentRecord[] Investment { get; set; }
        internal MonsterContinuityState Monsters { get; set; }
        internal bool UsesNetSettlement { get; set; }
        internal Dictionary<string, double> TrapPayments { get; } = new Dictionary<string, double>(StringComparer.Ordinal);
    }

    public static partial class StructuralEconomyService
    {
        public const string InvalidReason = "structural.economy.invalid";
        public const string InsufficientReason = "structural.economy.insufficient_mana";
        public const string UndoUnavailableReason = "structural.economy.undo_unavailable";

        internal static StructuralEconomyPreview PreviewFinalContentDraft(DetachedCanonicalSpatialSaveState current,
            DetachedCanonicalSpatialSaveState candidate, StructuralInvestmentRecord[] investment,
            string[] normalizedTargets, double balance, StructuralEconomySnapshot config,
            ContentAcquisitionEconomySnapshot acquisition, IReadOnlyList<FormulaModifier> modifiers = null,
            string[] explicitRetirements = null, string[] trapRetirements = null, TrapApparatusState apparatus = null,
            CorridorContentAuthority existingCorridor = null, CorridorContentAuthority finalCorridor = null)
        {
            var result = explicitRetirements == null
                ? PreviewFinalDraft(current, candidate, investment, normalizedTargets, balance, config, modifiers)
                : PreviewFinalRenovation(current, candidate, investment, normalizedTargets, explicitRetirements, balance, config, modifiers);
            if (result.Reason != null && result.Reason != InsufficientReason) return result;
            var owned = new HashSet<string>(current.Floors.SelectMany(f => f.RoomContents.Assignments).Select(a => a.AssignmentId)
                .Concat(current.LifecycleAndOwnership.ReturnedContents.Select(a => a.AssignmentId))
                .Concat(existingCorridor?.Assignments.Select(a => a.AssignmentId) ?? Enumerable.Empty<string>()), StringComparer.Ordinal);
            var additions = candidate.Floors.SelectMany(f => f.RoomContents.Assignments)
                .Select(a => new { a.AssignmentId, a.CategoryId, a.OptionId })
                .Concat(candidate.LifecycleAndOwnership.ReturnedContents.Select(a => new { a.AssignmentId, a.CategoryId, a.OptionId }))
                .Concat((finalCorridor?.Assignments ?? Array.Empty<CorridorContentAssignment>())
                    .Select(a => new { a.AssignmentId, a.CategoryId, a.OptionId }))
                .Where(a => !owned.Contains(a.AssignmentId)).OrderBy(a => a.AssignmentId, StringComparer.Ordinal).ToArray();
            foreach (var item in additions)
            {
                if (acquisition == null || !acquisition.TryPrice(item.CategoryId, item.OptionId, out double cost))
                { result.Reason = ContentAcquisitionEconomySnapshot.InvalidReason; return result; }
                if (item.CategoryId == CanonicalSpatialSaveContracts.TrapCategoryId)
                    result.TrapPayments.Add(item.AssignmentId, cost);
                result.ContentAcquisitionCost += cost; result.ContentAcquisitions++;
            }
            if (!StructuralEconomySnapshot.Nonnegative(result.ContentAcquisitionCost)) { result.Reason = InvalidReason; return result; }
            // Content never enters historical structural investment or its refund basis.
            result.Cost += result.ContentAcquisitionCost;
            result.GrossCost = result.Cost + result.ReusedInvestment;
            if (trapRetirements?.Length > 0)
            {
                if (apparatus == null || trapRetirements.Distinct(StringComparer.Ordinal).Count() != trapRetirements.Length ||
                    trapRetirements.Any(id => candidate.Floors.SelectMany(f => f.RoomContents.Assignments).Any(a => a.AssignmentId == id) ||
                        candidate.LifecycleAndOwnership.ReturnedContents.Any(a => a.AssignmentId == id) ||
                        finalCorridor?.Assignments.Any(a => a.AssignmentId == id) == true))
                { result.Reason = InvalidReason; return result; }
                // Absence from the durable owner is valid for a draft-only
                // acquisition that was removed again before any payment.
                result.TrapRetirementCredit = trapRetirements.Where(apparatus.Contains).Sum(apparatus.RefundBasis);
                if (!StructuralEconomySnapshot.Nonnegative(result.TrapRetirementCredit + result.Refund))
                { result.Reason = InvalidReason; return result; }
                result.Refund += result.TrapRetirementCredit;
                result.UsesNetSettlement = true;
            }
            result.Reason = null;
            RefreshBalance(result, balance, config); return result;
        }

        /// <summary>What several changes cost together. Each quote starts from the balance the one before it left.</summary>
        internal static StructuralEconomyPreview Combine(IReadOnlyList<StructuralEconomyPreview> quotes)
        {
            if (quotes == null || quotes.Count == 0) return null;
            if (quotes.Count == 1) return quotes[0];
            var last = quotes[quotes.Count - 1];
            return new StructuralEconomyPreview {
                Operation = last.Operation, CurrentMana = quotes[0].CurrentMana, ResultingMana = last.ResultingMana,
                RequiredReserveBefore = quotes[0].RequiredReserveBefore, RequiredReserveAfter = last.RequiredReserveAfter,
                BaseCost = quotes.Sum(quote => quote.BaseCost), Cost = quotes.Sum(quote => quote.Cost),
                ContentAcquisitionCost = quotes.Sum(quote => quote.ContentAcquisitionCost),
                ContentAcquisitions = quotes.Sum(quote => quote.ContentAcquisitions),
                TrapRetirementCredit = quotes.Sum(quote => quote.TrapRetirementCredit),
                MonsterProgressionCost = quotes.Sum(quote => quote.MonsterProgressionCost),
                MonsterRetirementCredit = quotes.Sum(quote => quote.MonsterRetirementCredit),
                GrossCost = quotes.Sum(quote => quote.GrossCost), RetainedInvestment = quotes.Sum(quote => quote.RetainedInvestment),
                ReusedInvestment = quotes.Sum(quote => quote.ReusedInvestment), ForfeitedInvestment = quotes.Sum(quote => quote.ForfeitedInvestment),
                RefundBasis = quotes.Sum(quote => quote.RefundBasis), Refund = quotes.Sum(quote => quote.Refund),
                CreditedRefund = quotes.Sum(quote => quote.CreditedRefund), UsesNetSettlement = quotes.Any(quote => quote.UsesNetSettlement),
                Reason = quotes.FirstOrDefault(quote => quote.Reason != null)?.Reason
            };
        }

        internal static void RefreshBalance(StructuralEconomyPreview preview, double balance, StructuralEconomySnapshot config)
        {
            if (preview == null || config == null || preview.Reason != null && preview.Reason != InsufficientReason && preview.Reason != MonsterRecoveryRules.Insufficient) return;
            if (preview.MonsterProgressionCost > 0 || preview.MonsterRetirementCredit > 0)
            {
                RefreshMonsterSettlement(preview, balance, config);
                return;
            }
            if (preview.UsesNetSettlement)
            {
                RefreshRenovationBalance(preview, balance, config);
                return;
            }
            preview.CurrentMana = balance;
            double afterSpend = balance - preview.Cost;
            preview.ResultingMana = afterSpend < 0 || preview.Operation == StructuralEditOperation.Movement
                ? afterSpend : config.AddWithinCapacity(afterSpend, preview.Refund);
            preview.CreditedRefund = afterSpend < 0 ? 0 : preview.ResultingMana - afterSpend;
            preview.Reason = !StructuralEconomySnapshot.Nonnegative(balance) ? InvalidReason :
                balance < preview.Cost ? InsufficientReason : balance - afterSpend != preview.Cost ? InvalidReason : null;
            if (preview.Reason == null && (preview.Cost > 0 || preview.RequiredReserveAfter > preview.RequiredReserveBefore) &&
                preview.ResultingMana < preview.RequiredReserveAfter) preview.Reason = MonsterRecoveryRules.Insufficient;
        }

        private static void RefreshMonsterSettlement(StructuralEconomyPreview preview, double balance, StructuralEconomySnapshot config)
        {
            preview.CurrentMana = balance;
            if (!StructuralEconomySnapshot.Nonnegative(balance) || !StructuralEconomySnapshot.Nonnegative(preview.Cost) ||
                !StructuralEconomySnapshot.Nonnegative(preview.Refund))
            {
                preview.Reason = InvalidReason;
                return;
            }
            // The approved fractional refund need not survive an inverse double subtraction.
            // Apply the net change once to the canonical wallet's existing representation.
            double final = balance + (preview.Refund - preview.Cost);
            // What the wallet holds over its limit is never taken away.
            preview.ResultingMana = Math.Min(Math.Max(config.ManaCapacity, balance - preview.Cost), final);
            preview.CreditedRefund = Math.Min(preview.Refund, Math.Max(0, config.ManaCapacity - (balance - preview.Cost)));
            preview.Reason = !StructuralEconomySnapshot.Nonnegative(preview.ResultingMana)
                ? final < 0 ? InsufficientReason : InvalidReason : null;
            if (preview.Reason == null && (preview.Cost > 0 || preview.RequiredReserveAfter > preview.RequiredReserveBefore) &&
                preview.ResultingMana < preview.RequiredReserveAfter) preview.Reason = MonsterRecoveryRules.Insufficient;
        }

        internal static StructuralEconomyPreview PreviewFinalDraft(DetachedCanonicalSpatialSaveState current,
            DetachedCanonicalSpatialSaveState candidate, StructuralInvestmentRecord[] investment,
            string[] normalizedTargets, double balance, StructuralEconomySnapshot config,
            IReadOnlyList<FormulaModifier> modifiers = null)
        {
            if (current == null || candidate == null) return new StructuralEconomyPreview { Reason = InvalidReason };
            var oldRooms = new HashSet<string>(current.Floors.SelectMany(f => f.Layout.Rooms).Select(r => r.RoomInstanceId), StringComparer.Ordinal);
            if (!candidate.Floors.SelectMany(f => f.Layout.Rooms).Any(r => !oldRooms.Contains(r.RoomInstanceId)))
                return PreviewFinalMovement(current, candidate, investment, normalizedTargets, balance, config, modifiers);
            var result = Prepare(current, candidate, investment, 0, config, StructuralEditOperation.Construction, null, modifiers, true);
            result.CurrentMana = balance; result.ResultingMana = balance;
            if (!result.IsAffordable || !StructuralEconomySnapshot.Nonnegative(balance) || normalizedTargets == null ||
                !normalizedTargets.SequenceEqual(normalizedTargets.Distinct(StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal)))
            { result.Reason = InvalidReason; return result; }
            foreach (var target in normalizedTargets)
            {
                if (!oldRooms.Contains(target)) { result.Reason = InvalidReason; return result; }
                var priced = Prepare(current, candidate, investment, 0, config, StructuralEditOperation.Movement, target, modifiers, true);
                if (!priced.IsAffordable) { result.Reason = InvalidReason; return result; }
                result.BaseCost += priced.BaseCost; result.Cost += priced.Cost;
                result.Investment.Single(record => record.StructureId == target).RenovationMana += priced.Cost;
            }
            if (!StructuralEconomySnapshot.Nonnegative(result.Cost) || !StructuralInvestment.Valid(result.Investment, candidate, int.MaxValue))
            { result.Reason = InvalidReason; return result; }
            result.Reason = null; RefreshBalance(result, balance, config); return result;
        }

        // Normalization owns geometry/intent only. All configured factors, formula rounding
        // and investment allocation remain in this existing economic authority.
        internal static StructuralEconomyPreview PreviewFinalMovement(DetachedCanonicalSpatialSaveState current,
            DetachedCanonicalSpatialSaveState candidate, StructuralInvestmentRecord[] investment,
            string[] normalizedTargets, double balance, StructuralEconomySnapshot config,
            IReadOnlyList<FormulaModifier> modifiers = null)
        {
            var result = new StructuralEconomyPreview { Operation = StructuralEditOperation.Movement,
                CurrentMana = balance, ResultingMana = balance, Reason = InvalidReason };
            if (normalizedTargets == null || current == null || candidate == null ||
                !StructuralEconomySnapshot.Nonnegative(balance) || !StructuralInvestment.Valid(investment, current, int.MaxValue) ||
                !StructuralInvestment.Valid(investment, candidate, int.MaxValue) ||
                !normalizedTargets.SequenceEqual(normalizedTargets.Distinct(StringComparer.Ordinal)
                    .OrderBy(value => value, StringComparer.Ordinal))) return result;
            var next = investment.Select(value => value.Copy()).ToArray();
            foreach (string target in normalizedTargets)
            {
                // Evaluate each independent target with the existing configured formula.
                // Resolve price independently of affordability, including costs above capacity.
                var priced = Prepare(current, candidate, investment, 0,
                    config, StructuralEditOperation.Movement, target, modifiers, true);
                if (!priced.IsAffordable) return result;
                result.BaseCost += priced.BaseCost; result.Cost += priced.Cost;
                var record = next.Single(value => value.StructureId == target);
                record.RenovationMana += priced.Cost;
            }
            result.ResultingMana = balance - result.Cost;
            if (!StructuralEconomySnapshot.Nonnegative(result.Cost)) return result;
            if (balance < result.Cost) { result.Reason = InsufficientReason; return result; }
            if (balance - result.ResultingMana != result.Cost || !StructuralInvestment.Valid(next, candidate, int.MaxValue)) return result;
            result.Investment = next; result.Reason = null; return result;
        }

        public static StructuralEconomyPreview Preview(StructuralEditPreview spatial,
            DetachedCanonicalSpatialSaveState current, StructuralInvestmentRecord[] investment,
            double balance, StructuralEconomySnapshot config, IReadOnlyList<FormulaModifier> modifiers = null)
        {
            if (spatial?.IsValid != true) return new StructuralEconomyPreview { Spatial = spatial,
                CurrentMana = balance, ResultingMana = balance, Reason = spatial?.ReasonCodes.FirstOrDefault() ?? InvalidReason };
            var result = Prepare(current, spatial.DetachedCandidate, investment, balance, config,
                spatial.Operation, spatial.TargetRoomInstanceId, modifiers);
            result.Spatial = spatial; return result;
        }

        public static StructuralEconomyPreview Preview(OptionalBranchEditPreview spatial,
            DetachedCanonicalSpatialSaveState current, StructuralInvestmentRecord[] investment,
            double balance, StructuralEconomySnapshot config,
            IReadOnlyList<FormulaModifier> modifiers = null)
        {
            StructuralEditOperation operation = spatial?.Operation == OptionalBranchEditOperation.Removal
                ? StructuralEditOperation.OptionalBranchRemoval
                : StructuralEditOperation.OptionalBranchConstruction;
            if (spatial?.IsSpatiallyValid != true) return new StructuralEconomyPreview
            {
                OptionalBranch = spatial, Operation = operation, CurrentMana = balance,
                ResultingMana = balance,
                Reason = spatial?.ReasonCodes.FirstOrDefault() ?? InvalidReason
            };
            var result = Prepare(current, spatial.DetachedCandidate, investment, balance, config,
                operation, null, modifiers);
            result.OptionalBranch = spatial;
            return result;
        }

        internal static StructuralEconomyPreview Prepare(DetachedCanonicalSpatialSaveState current,
            DetachedCanonicalSpatialSaveState candidate, StructuralInvestmentRecord[] investment,
            double balance, StructuralEconomySnapshot config, StructuralEditOperation operation,
            string target, IReadOnlyList<FormulaModifier> modifiers = null, bool priceOnly = false)
        {
            var result = new StructuralEconomyPreview { Operation = operation, CurrentMana = balance,
                ResultingMana = balance, Reason = InvalidReason };
            if (config == null || current == null || candidate == null || !StructuralEconomySnapshot.Nonnegative(balance) ||
                !StructuralInvestment.Valid(investment, current, int.MaxValue)) return result;
            try
            {
                var old = investment.ToDictionary(r => r.StructureId, r => r.Copy(), StringComparer.Ordinal);
                var next = StructuralInvestment.Zero(candidate).ToDictionary(r => r.StructureId, StringComparer.Ordinal);
                foreach (string id in next.Keys.ToArray()) if (old.TryGetValue(id, out var retained)) next[id] = retained.Copy();
                var beforeRooms = current.Floors.SelectMany(f => f.Layout.Rooms).ToArray();
                var afterRooms = candidate.Floors.SelectMany(f => f.Layout.Rooms).ToArray();
                var beforeEdges = current.Floors.SelectMany(f => f.Layout.Edges).ToArray();
                var afterEdges = candidate.Floors.SelectMany(f => f.Layout.Edges).ToArray();
                var carriedPhysicalTiles = new Dictionary<string, HashSet<TileCoordinate>>(StringComparer.Ordinal);

                // A replaced relationship carries investment only for infrastructure that survives.
                // Construction: old tail -> new incoming. Deletion: incoming -> new terminal.
                // Physical ownership follows the occupied tiles common to both relationships, rather
                // than the fresh edge ID. Renovation retains endpoint/edge IDs directly.
                foreach (var removed in beforeEdges.Where(e => !next.ContainsKey(e.EdgeId)))
                {
                    var successors = afterEdges.Where(e => !old.ContainsKey(e.EdgeId) &&
                        e.SourceNodeId == removed.SourceNodeId).ToArray();
                    if (successors.Length > 1) return result;
                    if (successors.Length == 1)
                    {
                        FloorRouteEdge successor = successors[0];
                        if (removed.ConnectionKind == FloorRouteConnectionKind.DirectDoorway &&
                            successor.ConnectionKind == FloorRouteConnectionKind.DirectDoorway)
                        {
                            Add(next[successor.EdgeId], old[removed.EdgeId]);
                            old[removed.EdgeId].ConstructionMana = 0;
                            old[removed.EdgeId].RenovationMana = 0;
                        }
                        else if (removed.ConnectionKind == FloorRouteConnectionKind.PhysicalCorridor &&
                            successor.ConnectionKind == FloorRouteConnectionKind.PhysicalCorridor &&
                            string.Equals(removed.CorridorDefinitionId, successor.CorridorDefinitionId,
                                StringComparison.Ordinal))
                        {
                            var previousTiles = new HashSet<TileCoordinate>(
                                removed.Footprint?.OccupiedTiles ?? Array.Empty<TileCoordinate>());
                            var carried = new HashSet<TileCoordinate>(
                                successor.Footprint?.OccupiedTiles ?? Array.Empty<TileCoordinate>());
                            carried.IntersectWith(previousTiles);
                            if (carried.Count != 0 && previousTiles.Count != 0)
                            {
                                StructuralInvestmentRecord retained = Share(old[removed.EdgeId],
                                    carried.Count, previousTiles.Count);
                                Add(next[successor.EdgeId], retained);
                                old[removed.EdgeId].ConstructionMana -= retained.ConstructionMana;
                                old[removed.EdgeId].RenovationMana -= retained.RenovationMana;
                                carriedPhysicalTiles[successor.EdgeId] = carried;
                            }
                        }
                    }
                }
                result.RefundBasis = old.Values.Where(r => !next.ContainsKey(r.StructureId))
                    .Sum(r => r.ConstructionMana + r.RenovationMana);
                result.Refund = Math.Floor(result.RefundBasis * config.RefundPercentage);
                if (!StructuralEconomySnapshot.Nonnegative(result.RefundBasis) ||
                    !StructuralEconomySnapshot.Nonnegative(result.Refund)) return result;
                if (operation == StructuralEditOperation.Deletion ||
                    operation == StructuralEditOperation.OptionalBranchRemoval)
                {
                    result.ResultingMana = config.AddWithinCapacity(balance, result.Refund);
                    result.CreditedRefund = result.ResultingMana - balance;
                }
                else
                {
                    RoomSpatialInstance room;
                    double roomBase;
                    var corridorBases = new Dictionary<string, double>(StringComparer.Ordinal);
                    Dictionary<string, double> constructionAllocations = null;
                    if (operation == StructuralEditOperation.Construction ||
                        operation == StructuralEditOperation.OptionalBranchConstruction)
                    {
                        room = null;
                        roomBase = 0d;
                        foreach (var edge in afterEdges.Where(e => !old.ContainsKey(e.EdgeId) &&
                            e.ConnectionKind == FloorRouteConnectionKind.PhysicalCorridor).OrderBy(e => e.EdgeId, StringComparer.Ordinal))
                        {
                            if (!config.TryCorridor(edge.CorridorDefinitionId, out double perTile)) return result;
                            var newlyMaterialized = new HashSet<TileCoordinate>(
                                edge.CorridorTiles ?? Array.Empty<TileCoordinate>());
                            if (carriedPhysicalTiles.TryGetValue(edge.EdgeId, out var carried))
                                newlyMaterialized.ExceptWith(carried);
                            corridorBases.Add(edge.EdgeId, perTile * newlyMaterialized.Count);
                        }
                        if (operation == StructuralEditOperation.Construction)
                        {
                            if (!PriceConstruction(candidate, old, corridorBases, config, modifiers,
                                out double constructionBase, out double constructionCost, out constructionAllocations)) return result;
                            result.BaseCost = constructionBase; result.Cost = constructionCost;
                        }
                        else result.BaseCost = corridorBases.Values.Sum();
                    }
                    else
                    {
                        room = beforeRooms.Single(r => r.RoomInstanceId == target);
                        if (!config.TryRoom(room.RoomDefinitionId, out roomBase)) return result;
                        if (operation == StructuralEditOperation.Movement) result.BaseCost = roomBase * config.MovementFactor;
                        else if (operation == StructuralEditOperation.Replacement)
                        {
                            var replacement = afterRooms.Single(r => r.RoomInstanceId == target);
                            if (!config.TryRoom(replacement.RoomDefinitionId, out double replacementBase)) return result;
                            result.BaseCost = roomBase * config.ReplacementFactor + Math.Max(0, replacementBase - roomBase);
                        }
                        else return result;
                    }
                    if (!StructuralEconomySnapshot.Nonnegative(result.BaseCost)) return result;
                    if (constructionAllocations == null)
                        result.Cost = new FormulaEngine().Evaluate(new FormulaInput(result.BaseCost, modifiers)).Value;
                    if (!StructuralEconomySnapshot.Nonnegative(result.Cost)) return result;
                    if (priceOnly && constructionAllocations == null) { result.Reason = null; return result; }
                    result.ResultingMana = priceOnly ? balance : balance - result.Cost;
                    if (!priceOnly && balance < result.Cost) { result.Reason = InsufficientReason; return result; }
                    // Reject balances too large to represent the exact configured charge in the existing double wallet.
                    if (!priceOnly && balance - result.ResultingMana != result.Cost) return result;
                    if (operation == StructuralEditOperation.Construction ||
                        operation == StructuralEditOperation.OptionalBranchConstruction)
                    {
                        if (constructionAllocations != null)
                            foreach (var allocation in constructionAllocations) next[allocation.Key].ConstructionMana += allocation.Value;
                        else
                        {
                            double assigned = 0;
                            foreach (var pair in corridorBases)
                            {
                                double share = result.BaseCost == 0 ? 0 : Math.Floor(result.Cost * (pair.Value / result.BaseCost));
                                next[pair.Key].ConstructionMana += share; assigned += share;
                            }
                            if (room != null) next[room.RoomInstanceId].ConstructionMana += result.Cost - assigned;
                            else if (assigned != result.Cost || corridorBases.Count == 0) return result;
                        }
                    }
                    else next[room.RoomInstanceId].RenovationMana += result.Cost;
                    double afterSpend = result.ResultingMana;
                    result.ResultingMana = priceOnly ? afterSpend : config.AddWithinCapacity(afterSpend, result.Refund);
                    result.CreditedRefund = result.ResultingMana - afterSpend;
                }
                result.Investment = next.Values.OrderBy(r => r.StructureId, StringComparer.Ordinal).ToArray();
                if (!StructuralEconomySnapshot.Nonnegative(result.ResultingMana) ||
                    !StructuralInvestment.Valid(result.Investment, candidate, int.MaxValue)) return result;
                result.Reason = null; return result;
            }
            catch { return result; }
        }

        private static bool PriceConstruction(DetachedCanonicalSpatialSaveState candidate,
            Dictionary<string, StructuralInvestmentRecord> old, Dictionary<string, double> corridorBases,
            StructuralEconomySnapshot config, IReadOnlyList<FormulaModifier> modifiers,
            out double baseCost, out double cost, out Dictionary<string, double> allocations)
        {
            baseCost = cost = 0; allocations = new Dictionary<string, double>(StringComparer.Ordinal);
            var units = candidate.Floors.SelectMany(f => f.Layout.Rooms).Where(r => !old.ContainsKey(r.RoomInstanceId))
                .OrderBy(r => r.RoomInstanceId, StringComparer.Ordinal).ToArray();
            if (units.Length == 0) return false;
            var corridorsByRoom = units.ToDictionary(r => r.RoomInstanceId, r => new Dictionary<string, double>(StringComparer.Ordinal), StringComparer.Ordinal);
            foreach (var floor in candidate.Floors)
                foreach (var edge in floor.Layout.Edges.Where(e => corridorBases.ContainsKey(e.EdgeId)))
                {
                    var destination = floor.Layout.Nodes.Single(n => n.NodeId == edge.DestinationNodeId);
                    var source = floor.Layout.Nodes.Single(n => n.NodeId == edge.SourceNodeId);
                    string owner = destination.Kind == FloorRouteNodeKind.Room ? destination.RoomInstanceId :
                        destination.Kind == FloorRouteNodeKind.Completion ? source.RoomInstanceId : null;
                    if (edge.AuthoredGeometry != null && (owner == null || !corridorsByRoom.ContainsKey(owner)))
                        owner = source.RoomInstanceId;
                    if (owner == null || !corridorsByRoom.TryGetValue(owner, out var corridors)) return false;
                    corridors.Add(edge.EdgeId, corridorBases[edge.EdgeId]);
                }
            foreach (var room in units)
            {
                if (!config.TryRoom(room.RoomDefinitionId, out double roomBase)) return false;
                var corridors = corridorsByRoom[room.RoomInstanceId];
                double unitBase = roomBase + corridors.Values.Sum();
                double unitCost = new FormulaEngine().Evaluate(new FormulaInput(unitBase, modifiers)).Value;
                if (!StructuralEconomySnapshot.Nonnegative(unitCost)) return false;
                double assigned = 0;
                foreach (var pair in corridors.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                {
                    double share = unitBase == 0 ? 0 : Math.Floor(unitCost * (pair.Value / unitBase));
                    allocations.Add(pair.Key, share); assigned += share;
                }
                allocations.Add(room.RoomInstanceId, unitCost - assigned);
                baseCost += unitBase; cost += unitCost;
            }
            return StructuralEconomySnapshot.Nonnegative(baseCost) && StructuralEconomySnapshot.Nonnegative(cost);
        }

        private static StructuralInvestmentRecord Share(StructuralInvestmentRecord source,
            int carriedTiles, int previousTiles) => new StructuralInvestmentRecord
        {
            StructureId = source.StructureId,
            ConstructionMana = Math.Floor(source.ConstructionMana * carriedTiles / previousTiles),
            RenovationMana = Math.Floor(source.RenovationMana * carriedTiles / previousTiles)
        };

        private static void Add(StructuralInvestmentRecord destination, StructuralInvestmentRecord source)
        {
            destination.ConstructionMana += source.ConstructionMana;
            destination.RenovationMana += source.RenovationMana;
        }

        internal static StructuralEditOperation Operation(DetachedCanonicalMutationRequest request) =>
            request.Kind == DetachedCanonicalMutationKind.StructuralConstruction ? StructuralEditOperation.Construction :
            request.Kind == DetachedCanonicalMutationKind.StructuralMovement ? StructuralEditOperation.Movement :
            request.Kind == DetachedCanonicalMutationKind.StructuralReplacement ? StructuralEditOperation.Replacement :
            request.Kind == DetachedCanonicalMutationKind.OptionalBranchConstruction ? StructuralEditOperation.OptionalBranchConstruction :
            request.Kind == DetachedCanonicalMutationKind.OptionalBranchRemoval ? StructuralEditOperation.OptionalBranchRemoval : StructuralEditOperation.Deletion;
        internal static bool IsStructural(DetachedCanonicalMutationRequest request) => request != null &&
            (request.Kind >= DetachedCanonicalMutationKind.StructuralConstruction &&
             request.Kind <= DetachedCanonicalMutationKind.StructuralDeletion ||
             request.Kind == DetachedCanonicalMutationKind.OptionalBranchConstruction ||
             request.Kind == DetachedCanonicalMutationKind.OptionalBranchRemoval);
        internal static string Target(DetachedCanonicalMutationRequest request) =>
            request.MovementIntent?.RoomInstanceId ?? request.ReplacementIntent?.RoomInstanceId ?? request.DeletionIntent?.TargetRoomInstanceId;
    }
}
