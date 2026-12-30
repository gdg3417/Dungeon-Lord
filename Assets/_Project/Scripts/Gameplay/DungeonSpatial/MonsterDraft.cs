using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Economy;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    public enum MonsterDraftOperation { Recruit = 1, Advance = 2, Retire = 3, Replace = 4, ChangeClass = 5 }

    [Serializable]
    public sealed class MonsterDraftIntent
    {
        public MonsterDraftOperation Operation;
        public string FloorId, RoomId, AssignmentId, ExpectedOptionId, NewOptionId, AcquiredId;
        public int ExpectedLevel, TargetLevel;
        public TileCoordinate Position;
        // Only for a change of class and for hiring in a form, which the draft of the current game does not know. So these are
        // never written into one. No class yet: null.
        internal string ExpectedProfile, NewProfile;

        internal bool Acquires => Operation == MonsterDraftOperation.Recruit || Operation == MonsterDraftOperation.Replace;
        internal bool Retires => Operation == MonsterDraftOperation.Retire || Operation == MonsterDraftOperation.Replace;
        internal bool HasExactPayload => Enum.IsDefined(typeof(MonsterDraftOperation), Operation) &&
            (Operation == MonsterDraftOperation.Recruit
                ? string.IsNullOrEmpty(AssignmentId) && string.IsNullOrEmpty(ExpectedOptionId) && ExpectedLevel == 0
                : CanonicalSpatialSaveContracts.IsPersistentId(AssignmentId) &&
                  !string.IsNullOrEmpty(ExpectedOptionId) && ExpectedLevel > 0) &&
            (Acquires
                ? !string.IsNullOrEmpty(NewOptionId) && CanonicalSpatialSaveContracts.IsPersistentId(AcquiredId) && TargetLevel > 0 &&
                  (Operation == MonsterDraftOperation.Recruit || string.IsNullOrEmpty(NewProfile))
                : string.IsNullOrEmpty(NewOptionId) && string.IsNullOrEmpty(AcquiredId) && Position.Equals(default(TileCoordinate)) &&
                  string.IsNullOrEmpty(NewProfile) == (Operation != MonsterDraftOperation.ChangeClass) &&
                  (Operation == MonsterDraftOperation.Advance ? TargetLevel > ExpectedLevel : TargetLevel == 0)) &&
            (Acquires ? !string.IsNullOrEmpty(FloorId) && !string.IsNullOrEmpty(RoomId) :
                string.IsNullOrEmpty(FloorId) == string.IsNullOrEmpty(RoomId));

        internal MonsterDraftIntent Copy() => (MonsterDraftIntent)MemberwiseClone();
    }

    public sealed partial class DungeonDraftContext
    {
        internal string MonsterRuleIdentity { get; set; }

        internal DungeonDraftContentPreview PreviewMonster(DetachedCanonicalSpatialSaveState spatial, MonsterDraftIntent intent,
            bool verifyAcquiredId)
        {
            var rejected = new DungeonDraftContentPreview { Reason = MonsterProgressionRules.Invalid };
            if (MonsterRuleIdentity == null || intent == null || !Validate(spatial)) return rejected;
            var candidate = Copy(spatial);
            if (intent.Operation != MonsterDraftOperation.Recruit)
            {
                var floor = candidate.Floors.SingleOrDefault(f => f.FloorInstanceId == intent.FloorId);
                var roomOwner = floor?.RoomContents.Assignments.SingleOrDefault(a => a.AssignmentId == intent.AssignmentId);
                var custody = candidate.LifecycleAndOwnership.ReturnedContents.SingleOrDefault(a => a.AssignmentId == intent.AssignmentId);
                bool placed = roomOwner?.CategoryId == CanonicalSpatialSaveContracts.MonsterCategoryId &&
                    roomOwner.OptionId == intent.ExpectedOptionId && roomOwner.RoomInstanceId == intent.RoomId;
                bool returned = string.IsNullOrEmpty(intent.FloorId) && string.IsNullOrEmpty(intent.RoomId) &&
                    custody?.CategoryId == CanonicalSpatialSaveContracts.MonsterCategoryId && custody.OptionId == intent.ExpectedOptionId;
                if (!placed && !returned) return rejected;
                if (intent.Retires)
                {
                    if (placed)
                        floor.RoomContents.Assignments = floor.RoomContents.Assignments.Where(a => a.AssignmentId != intent.AssignmentId).ToArray();
                    else
                        candidate.LifecycleAndOwnership.ReturnedContents = candidate.LifecycleAndOwnership.ReturnedContents
                            .Where(a => a.AssignmentId != intent.AssignmentId).ToArray();
                }
            }
            if (!intent.Acquires) return new DungeonDraftContentPreview { Candidate = candidate };
            var result = PreviewContent(candidate, ContentIntent(DungeonDraftContentOperation.Acquire, intent.FloorId,
                intent.RoomId, categoryId: CanonicalSpatialSaveContracts.MonsterCategoryId, optionId: intent.NewOptionId,
                position: intent.Position));
            if (!result.IsValid) return result;
            if (verifyAcquiredId && result.Assignment.AssignmentId != intent.AcquiredId ||
                MonsterContinuity.Owned(spatial).Any(owned => owned.Id == result.Assignment.AssignmentId)) return rejected;
            return result;
        }
    }

    public sealed partial class TransactionalDungeonDraft
    {
        internal DungeonDraftContentPreview PreviewMonster(MonsterDraftIntent intent) => context.PreviewMonster(presented, intent, false);
        internal IEnumerable<MonsterDraftIntent> MonsterIntents() =>
            commands.Where(command => command.Monster != null).Select(command => command.Monster.Copy());

        private bool HasRetainedMonsterAdvancement()
        {
            var advanced = commands.Where(command => command.Monster?.Operation == MonsterDraftOperation.Advance)
                .Select(command => command.Monster.AssignmentId).ToHashSet(StringComparer.Ordinal);
            return advanced.Count > 0 && MonsterContinuity.Owned(presented).Any(monster => advanced.Contains(monster.Id));
        }

        internal bool ChangeMonster(MonsterDraftIntent accepted)
        {
            if (IsClosed || Durability == DraftDurability.Unknown || commands.Count >= context.Limits.Raw.MaximumArrayElements)
                return false;
            var command = new DungeonDraftCommand { Sequence = commands.Count + 1L, Kind = DungeonDraftCommandKind.Monster,
                Monster = accepted?.Copy() };
            if (!Apply(command)) return false;
            commands.Add(command);
            if (Durability != DraftDurability.Failed) Durability = DraftDurability.Pending;
            Reason = Durability == DraftDurability.Failed ? FailedReason : PendingReason;
            return true;
        }
    }

    internal static class MonsterDraftEconomy
    {
        internal static void AdjustQuote(StructuralEconomyPreview quote, DetachedCompleteSaveValidationResult owned,
            DetachedCanonicalSpatialSaveState final, IEnumerable<MonsterDraftIntent> intents,
            DetachedCurrentTargetValidationContext context, ContentAcquisitionEconomySnapshot acquisition,
            StructuralEconomySnapshot economy, double balance, out MonsterContinuityState continuity)
        {
            continuity = null;
            if (quote.Reason != null && quote.Reason != StructuralEconomyService.InsufficientReason &&
                quote.Reason != MonsterRecoveryRules.Insufficient) return;
            var rules = context.MonsterRecovery;
            try
            {
                if (owned.MonsterContinuity.HasInvestment)
                {
                    var ordered = intents.ToArray();
                    var blocked = MonsterCapturedObligations.Find(owned, context, ordered);
                    string reason = Apply(owned, final, ordered, rules, acquisition, blocked.Contains,
                        out continuity, out double cost, out double refund);
                    if (reason != null) { quote.Reason = reason; return; }
                    quote.MonsterProgressionCost = cost;
                    quote.MonsterRetirementCredit = refund;
                    quote.Cost += cost;
                    quote.GrossCost += cost;
                    quote.Refund += refund;
                    quote.UsesNetSettlement |= refund > 0;
                }
                quote.RequiredReserveBefore = MonsterContinuity.RequiredReserve(owned.State, rules, owned.MonsterContinuity);
                quote.RequiredReserveAfter = MonsterContinuity.RequiredReserve(final, rules, continuity);
                StructuralEconomyService.RefreshBalance(quote, balance, economy);
            }
            catch (Exception error) when (error is ArgumentException || error is InvalidOperationException || error is OverflowException)
            {
                quote.Reason = MonsterProgressionRules.Invalid;
            }
        }

        // Project the final ownership exactly once. Draft-only purchases removed from the
        // final union have no charge or refund. Existing retirements refund only prior payments.
        internal static string Apply(DetachedCompleteSaveValidationResult owned, DetachedCanonicalSpatialSaveState final,
            IEnumerable<MonsterDraftIntent> intents, MonsterRecoveryRules rules, ContentAcquisitionEconomySnapshot acquisition,
            Func<string, bool> canDebitCapturedCondition, out MonsterContinuityState proposed, out double progressionCost,
            out double retirementRefund) => Apply(owned.State, owned.MonsterContinuity, final, intents, rules, acquisition,
                canDebitCapturedCondition, out proposed, out progressionCost, out retirementRefund);

        internal static string Apply(DetachedCanonicalSpatialSaveState before, MonsterContinuityState prior,
            DetachedCanonicalSpatialSaveState final, IEnumerable<MonsterDraftIntent> intents, MonsterRecoveryRules rules,
            ContentAcquisitionEconomySnapshot acquisition, Func<string, bool> canDebitCapturedCondition,
            out MonsterContinuityState proposed, out double progressionCost, out double retirementRefund)
        {
            proposed = null; progressionCost = 0; retirementRefund = 0;
            if (prior?.HasInvestment != true || rules?.Progression == null || acquisition == null)
                return MonsterProgressionRules.Invalid;
            var terms = rules.Progression;
            var finalOwned = MonsterContinuity.Owned(final).ToDictionary(item => item.Id, item => item.Option, StringComparer.Ordinal);
            var priorOwned = MonsterContinuity.Owned(before).ToDictionary(item => item.Id, item => item.Option, StringComparer.Ordinal);
            var byId = prior.Records.ToDictionary(record => record.AssignmentId, record => record.Copy(), StringComparer.Ordinal);
            var acquisitions = new Dictionary<string, MonsterDraftIntent>(StringComparer.Ordinal);
            var ordered = intents.ToArray();
            foreach (var intent in ordered)
            {
                if (!intent.HasExactPayload || intent.Acquires && !acquisitions.TryAdd(intent.AcquiredId, intent))
                    return MonsterProgressionRules.Invalid;
            }
            foreach (var entry in finalOwned.OrderBy(item => item.Key, StringComparer.Ordinal))
            {
                if (priorOwned.TryGetValue(entry.Key, out string oldOption))
                {
                    if (oldOption != entry.Value) return MonsterProgressionRules.Invalid;
                    continue;
                }
                acquisitions.TryGetValue(entry.Key, out var intent);
                int level = intent?.TargetLevel ?? rules.InitialLevel;
                if (intent != null && intent.NewOptionId != entry.Value ||
                    !acquisition.TryPrice(CanonicalSpatialSaveContracts.MonsterCategoryId, entry.Value, out double price) ||
                    !terms.TryGetStats(entry.Value, level, out _) ||
                    intent?.NewProfile != null && !(terms.IsForm(intent.NewProfile) && terms.KindOf(intent.NewProfile) == entry.Value))
                    return MonsterProgressionRules.Invalid;
                byId.Add(entry.Key, terms.Recruit(entry.Key, entry.Value, level, price, intent?.NewProfile));
                if (intent?.NewProfile != null) progressionCost += terms.UnpaidParts(null, intent.NewProfile).Sum(part => part.Mana);
                if (level > rules.InitialLevel) progressionCost += terms.ProgressionMana(rules.InitialLevel, level);
            }
            var retired = new HashSet<string>(StringComparer.Ordinal);
            var expectedLevels = byId.ToDictionary(item => item.Key, item => item.Value.Level, StringComparer.Ordinal);
            foreach (var entry in acquisitions)
                if (!expectedLevels.ContainsKey(entry.Key)) expectedLevels.Add(entry.Key, entry.Value.TargetLevel);
            foreach (var intent in ordered)
            {
                if (intent.Operation == MonsterDraftOperation.Advance)
                {
                    if (!expectedLevels.TryGetValue(intent.AssignmentId, out int expected) || expected != intent.ExpectedLevel)
                        return TransactionalDungeonDraft.StaleReason;
                    if (intent.TargetLevel > terms.MaximumLevel) return MonsterProgressionRules.LevelCap;
                    expectedLevels[intent.AssignmentId] = intent.TargetLevel;
                    if (!finalOwned.TryGetValue(intent.AssignmentId, out string option)) continue;
                    if (!byId.TryGetValue(intent.AssignmentId, out var individual) || intent.ExpectedOptionId != option ||
                        individual.Level != intent.ExpectedLevel) return TransactionalDungeonDraft.StaleReason;
                    if (canDebitCapturedCondition(intent.AssignmentId)) return MonsterCapturedObligations.Blocked;
                    string reason = terms.TryAdvance(individual, option, intent.TargetLevel, rules, out var advanced, out double charge);
                    if (reason != null) return reason;
                    progressionCost += charge;
                    byId[intent.AssignmentId] = advanced;
                }
                else if (intent.Operation == MonsterDraftOperation.ChangeClass)
                {
                    // Bought directly and never with a draft, so the monster is always one that the player owns already.
                    if (!priorOwned.ContainsKey(intent.AssignmentId) || !finalOwned.TryGetValue(intent.AssignmentId, out string option) ||
                        !byId.TryGetValue(intent.AssignmentId, out var individual) || intent.ExpectedOptionId != option ||
                        individual.Level != intent.ExpectedLevel || individual.ActiveProfile != intent.ExpectedProfile)
                        return TransactionalDungeonDraft.StaleReason;
                    if (canDebitCapturedCondition(intent.AssignmentId)) return MonsterCapturedObligations.Blocked;
                    // Who becomes a boss stands in the right room already. In storage nobody becomes one.
                    if (MonsterContinuity.BossRefusal(final, intent.AssignmentId, intent.NewProfile, terms) is string refused) return refused;
                    string reason = terms.TryChangeClass(individual, option, intent.NewProfile, rules, out var changed, out double charge);
                    if (reason != null) return reason;
                    progressionCost += charge;
                    byId[intent.AssignmentId] = changed;
                }
                else if (intent.Retires && priorOwned.TryGetValue(intent.AssignmentId, out string retiredOption))
                {
                    if (intent.ExpectedOptionId != retiredOption || finalOwned.ContainsKey(intent.AssignmentId) ||
                        expectedLevels[intent.AssignmentId] != intent.ExpectedLevel ||
                        !retired.Add(intent.AssignmentId) || !byId.TryGetValue(intent.AssignmentId, out var individual))
                        return TransactionalDungeonDraft.StaleReason;
                    retirementRefund += terms.RetirementRefund(individual.Investment);
                }
            }
            if (priorOwned.Keys.Any(id => !finalOwned.ContainsKey(id) && !retired.Contains(id)) ||
                !StructuralEconomySnapshot.Nonnegative(retirementRefund) || !StructuralEconomySnapshot.Nonnegative(progressionCost))
                return MonsterProgressionRules.Invalid;
            proposed = new MonsterContinuityState(finalOwned.Keys.OrderBy(id => id, StringComparer.Ordinal)
                .Select(id => byId[id]).ToArray(), true, prior.HasRevivalRestoration, prior.Achievements);
            // A boss that was hired, moved or taken out of storage.
            if (prior.HasProfiles && !MonsterContinuity.BossesFit(proposed, final, terms)) return MonsterProgressionRules.BossRoom;
            return MonsterContinuity.Valid(proposed, final, rules, int.MaxValue) ? null : MonsterProgressionRules.Invalid;
        }
    }
}
