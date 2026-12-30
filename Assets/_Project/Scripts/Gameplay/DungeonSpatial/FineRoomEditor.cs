using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>
    /// Edits the content of rooms and corridors of the running native dungeon. The player collects changes in a durable
    /// draft and saves them together. Play goes on meanwhile, so every quote comes from the dungeon as it is now, and the
    /// save checks everything again. <see cref="Poll"/> is called on every frame of an open editor.
    /// </summary>
    internal sealed class FineRoomEditor
    {
        private readonly FineLiveDungeon live;
        private readonly DetachedCurrentTargetValidationContext context;
        private readonly SaveSpatialMigrationLimitsProfile limits;
        private readonly ISpatialMigrationFileSystem files;
        private readonly string path;
        private readonly List<DungeonDraftCommand> changes = new List<DungeonDraftCommand>();
        // The changes that belong to the one before them: one step back takes the whole action back.
        private readonly HashSet<int> joined = new HashSet<int>();
        private DungeonDraftCommand proposedStep;
        // Building steps that only the question holds, so that one item of several can be tried out alone.
        private DungeonDraftCommand[] assumed = Array.Empty<DungeonDraftCommand>();
        private FileDungeonDraftStore store;
        private DungeonDraftJournal journal;
        private byte[] acknowledged;
        private FineLiveDungeon.PreviewRequest asked;

        internal FineRoomEditor(string savePath, ISpatialMigrationFileSystem files, FineLiveDungeon live,
            DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits)
        {
            this.live = live ?? throw new ArgumentNullException(nameof(live));
            this.files = files; this.context = context; this.limits = limits;
            path = savePath + ".fine-room-content-draft";
            Load();
        }

        /// <summary>How much of a room the items of one category take in the draft, and how much there is, in the largest unit
        /// that counts every item of the category exactly. Null when the draft does not have this room.</summary>
        internal (int Used, int Maximum)? RoomUse(string floor, string room, string category)
        {
            sizes ??= UnityEngine.JsonUtility.FromJson<FineDetachedForeground.Manifest>(System.Text.Encoding.UTF8.GetString(context.GetFineManifest())).Rows;
            var (kind, column) = category == MvpDungeonPlacements.MvpDungeonPlacementIds.MonsterCategoryId ? (FineCategory.Monster, 0) :
                category == MvpDungeonPlacements.MvpDungeonPlacementIds.TrapCategoryId ? (FineCategory.Trap, 1) : (FineCategory.Loot, 2);
            var items = sizes.Where(row => row.Kind == kind.ToString()).ToDictionary(row => row.Id, row => row.Values[0]);
            int Common(int a, int b) { while (b != 0) (a, b) = (b, a % b); return a; }
            int one = items.Values.Aggregate(Common);
            var owner = Spatial.Floors.SingleOrDefault(item => item.FloorInstanceId == floor);
            string definition = owner?.Layout.Rooms.SingleOrDefault(item => item.RoomInstanceId == room)?.RoomDefinitionId;
            if (definition == null) return null;
            return (owner.RoomContents.Assignments.Where(item => item.RoomInstanceId == room && item.CategoryId == category).Sum(item => items[item.OptionId]) / one,
                sizes.Single(row => row.Kind == "Room" && row.Id == definition).Values[column] / one);
        }
        private FineDetachedForeground.Row[] sizes;

        internal string PriceIdentity => context.FineContentPricing?.Identity;
        /// <summary>The mana that a new item costs, from the same prices that the dungeon charges.</summary>
        internal bool TryPrice(string category, string option, out double mana)
        { mana = 0; return context.FineContentPricing?.TryPrice(category, option, out mana) == true; }

        /// <summary>Why this cannot stand in this room of the draft, or null. Only a boss is that particular.</summary>
        internal string RoomRefusal(string floor, string room, string profile) =>
            profile == null || !(context.MonsterRecovery.Progression.OnlyRoom(profile) is string only) || Spatial.Floors.SingleOrDefault(item => item.FloorInstanceId == floor)
                ?.Layout.Rooms.Any(item => item.RoomInstanceId == room && item.RoomDefinitionId == only) == true ? null : MonsterProgressionRules.BossRoom;

        /// <summary>The research that is still missing for this item, or null.</summary>
        internal ResearchProjectCatalog.Project MissingResearch(string option) =>
            context.RecoveryInputs.ResearchProjects.Missing(Kind(option), live.Latest.Runtime.completedResearch) ??
            context.RecoveryInputs.ResearchProjects.Missing(option, live.Latest.Runtime.completedResearch);

        /// <summary>Whether mana allows a change on top of the draft, in the numbers that a player sees.</summary>
        internal readonly struct Affordability
        {
            internal readonly double Price, Total;
            internal readonly long Held, Added;
            internal Affordability(double price, long added, double total, long held)
            { Price = price; Added = added; Total = total; Held = held; }
            /// <summary>What is left when the mana held back for healing stays untouched.</summary>
            internal double Usable => Math.Max(0, Total - Held);
            // The same rule as in the quote: something that costs mana, or needs more to be held back, may not touch it.
            internal bool IsAffordable => Total >= Price && (Price <= 0 && Added <= 0 || Total - Price >= Held + Added);
        }

        // A form is hired as its kind.
        private string Kind(string option) => context.MonsterRecovery.Progression.IsForm(option) ? context.MonsterRecovery.Progression.KindOf(option) : option;

        /// <summary>A new monster at a level, of a kind or in a form: its price, the price of the form and the price of the levels.</summary>
        internal bool TryPrice(string category, string option, int level, out double mana)
        {
            if (!TryPrice(category, Kind(option), out mana)) return false;
            if (Kind(option) != option) mana += context.MonsterRecovery.Progression.UnpaidParts(null, option).Sum(part => part.Mana);
            if (level > 1) mana += context.MonsterRecovery.Progression.ProgressionMana(1, level);
            return true;
        }

        /// <summary>One or more levels for a monster that the player owns.</summary>
        internal static Affordability AffordUpgrade(MonsterRecoveryRules rules, DetachedCanonicalSpatialSaveState spatial,
            MonsterContinuityRecord monster, double total, long held, int levels = 1)
        {
            string profile = monster.ProfileOf(MonsterContinuity.Owned(spatial).Single(item => item.Id == monster.AssignmentId).Option);
            return new Affordability(rules.Progression.ProgressionMana(monster.Level, monster.Level + levels),
                AddedReserve(rules, spatial, monster, profile, profile, monster.Level + levels), total, held);
        }

        /// <summary>A class for a monster that the player owns: its price, or the fee for one that was paid before.</summary>
        internal static Affordability AffordClass(MonsterRecoveryRules rules, DetachedCanonicalSpatialSaveState spatial,
            MonsterContinuityRecord monster, string profile, double total, long held)
        {
            string now = monster.ProfileOf(MonsterContinuity.Owned(spatial).Single(item => item.Id == monster.AssignmentId).Option);
            return new Affordability(rules.Progression.ChangeMana(monster, profile), AddedReserve(rules, spatial, monster, now, profile, monster.Level), total, held);
        }

        // Only monsters on an open floor need mana to be held back.
        private static long AddedReserve(MonsterRecoveryRules rules, DetachedCanonicalSpatialSaveState spatial, MonsterContinuityRecord monster,
            string from, string to, int level) => spatial.Floors.Any(floor => floor.ActivationState == FloorActivationState.Active &&
                floor.RoomContents.Assignments.Any(item => item.AssignmentId == monster.AssignmentId))
            ? MonsterContinuity.RequiredReserve(to, rules, level) - MonsterContinuity.RequiredReserve(from, rules, monster.Level) : 0;
        internal Affordability AffordUpgrade(string assignment, int levels = 1) =>
            AffordUpgrade(context.MonsterRecovery, Spatial, Continuity(assignment), ManaAfterDraft, HeldBack, levels);
        /// <summary>The level of a monster as the draft leaves it, or zero.</summary>
        internal int Level(string assignment) => Continuity(assignment)?.Level ?? 0;
        /// <summary>The class of a monster, or null when it has none.</summary>
        internal string Class(string assignment) => Continuity(assignment)?.ActiveProfile;
        /// <summary>The mana that comes back when a monster or trap leaves for good: all of it while it is only in the draft.</summary>
        internal double Refund(string assignment)
        {
            var placed = Placement(assignment);
            var monster = Continuity(assignment);
            bool owned = live.Latest.Placements?.Any(item => item.AssignmentId == assignment) == true;
            if (monster?.Investment != null)
                return !owned && monster.Investment.TryPaidAmounts(monster.Level, out decimal bought, out decimal raised) ? (double)(bought + raised) :
                    context.MonsterRecovery.Progression.RetirementRefund(monster.Investment);
            var traps = live.Latest.Runtime.trapApparatus;
            return owned ? traps?.Contains(assignment) == true ? traps.RefundBasis(assignment) : 0 : placed?.PaidMana ?? 0;
        }
        /// <summary>The highest level that research has opened.</summary>
        internal int MaximumLevel => context.RecoveryInputs.ResearchProjects.MonsterLevelLimit(live.Latest.Runtime.completedResearch);
        /// <summary>How many levels can be bought at once: one, and what research has opened.</summary>
        internal int[] LevelSteps => context.RecoveryInputs.ResearchProjects.MonsterLevelSteps(live.Latest.Runtime.completedResearch).Prepend(1).ToArray();
        /// <summary>What comes back for the change that is tried out.</summary>
        internal double ProposalRefund { get; private set; }

        /// <summary>A new item, or with a price of zero one that comes back from storage. The replaced item leaves the floor.</summary>
        internal Affordability Afford(string floor, string category, string option, double price, string assignment = null,
            string replaced = null, int level = 0)
        {
            // Only monsters on an open floor need mana to be held back.
            bool monster = category == MvpDungeonPlacements.MvpDungeonPlacementIds.MonsterCategoryId &&
                Spatial.Floors.Any(item => item.FloorInstanceId == floor && item.ActivationState == FloorActivationState.Active);
            // A monster from another open floor has its mana held back already.
            bool held = monster && assignment != null && Spatial.Floors.Any(item => item.ActivationState == FloorActivationState.Active &&
                item.RoomContents.Assignments.Any(value => value.AssignmentId == assignment));
            long added = !monster || held ? 0 : level > 0 ? MonsterContinuity.RequiredReserve(option, context.MonsterRecovery, level) :
                MonsterContinuity.RequiredReserve(option, context.MonsterRecovery, Continuity(assignment));
            var leaving = monster ? Continuity(replaced) : null;
            if (leaving != null)
                added -= MonsterContinuity.RequiredReserve(MonsterContinuity.Owned(Spatial).Single(item => item.Id == replaced).Option,
                    context.MonsterRecovery, leaving);
            return new Affordability(replaced == null ? price : price - Refund(replaced), added, ManaAfterDraft, HeldBack);
        }

        /// <summary>The mana of the running dungeon after the changes in the draft.</summary>
        internal double ManaAfterDraft => live.Latest.Runtime.structureRuntime.ManaReserve -
            (draftedQuote == null ? 0 : draftedQuote.CurrentMana - draftedQuote.ResultingMana);
        /// <summary>The mana that the dungeon holds back for healing with the changes in the draft.</summary>
        internal long HeldBack => MonsterContinuity.RequiredReserve(Spatial, context.MonsterRecovery, Monsters);
        /// <summary>The monsters with the changes in the draft, or null without any change.</summary>
        internal MonsterContinuityState DraftedMonsters => drafted?.Continuity;
        private MonsterContinuityState Monsters => drafted?.Continuity ?? live.Latest.Runtime.monsterContinuity;
        private MonsterContinuityRecord Continuity(string assignment) => assignment == null ? null :
            Monsters?.Records.SingleOrDefault(record => record.AssignmentId == assignment);

        /// <summary>The mana behind a refusal: of the change that is tried out, or of the whole draft. Null when the
        /// reason of the refusal is another one.</summary>
        internal Affordability? Shortage()
        {
            if (Reason != MonsterRecoveryRules.Insufficient && Reason != Economy.StructuralEconomyService.InsufficientReason) return null;
            var purchase = Proposal?.Purchases.FirstOrDefault();
            var custody = Proposal as FineRoomCustodyIntent;
            var roster = Proposal as FineRoomRosterIntent;
            int level = roster?.PurchaseLevels.FirstOrDefault() ?? 0;
            if (purchase != null && TryPrice(purchase.CategoryId, purchase.OptionId, level, out double price))
                return Afford(Proposal.FloorInstanceId, purchase.CategoryId, purchase.OptionId, price,
                    replaced: roster?.Retirements.FirstOrDefault()?.AssignmentId ?? custody?.Returns.FirstOrDefault(),
                    level: level);
            if (roster?.Advances.Length > 0) return AffordUpgrade(roster.Advances[0].AssignmentId, roster.Advances[0].TargetLevel - roster.Advances[0].Level);
            if (roster?.Transfers.Length > 0)
            {
                string moved = roster.Transfers[0].AssignmentId;
                return Afford(Proposal.FloorInstanceId, MvpDungeonPlacements.MvpDungeonPlacementIds.MonsterCategoryId,
                    MonsterContinuity.Owned(Spatial).Single(item => item.Id == moved).Option, 0, moved);
            }
            string back = custody?.Redeployments.FirstOrDefault()?.AssignmentId;
            if (back != null)
            {
                var item = Spatial.LifecycleAndOwnership.ReturnedContents.Single(value => value.AssignmentId == back);
                return Afford(Proposal.FloorInstanceId, item.CategoryId, item.OptionId, 0, back);
            }
            double total = live.Latest.Runtime.structureRuntime.ManaReserve;
            long held = MonsterContinuity.RequiredReserve(live.Latest.Runtime.validatedCanonicalSpatialState, context.MonsterRecovery,
                live.Latest.Runtime.monsterContinuity);
            return draftedQuote == null ? new Affordability(0, 0, total, held) :
                new Affordability(draftedQuote.Cost, draftedQuote.RequiredReserveAfter - held, total, held);
        }

        internal string RemovalIdentity => FineNativeRoomContent.RemovalIdentity(context.FineRemovalPolicy);
        /// <summary>The changes in the draft, in their order.</summary>
        internal IReadOnlyList<DungeonDraftCommand> Changes => changes;
        /// <summary>The building steps of the draft, as the building rules read them.</summary>
        internal DungeonDraftCommand[] BuildingSteps => changes.Where(change => change.Kind == DungeonDraftCommandKind.FineBuilding)
            .Select(change => change.FineBuilding.Step()).ToArray();
        /// <summary>The floor of the last change, or null.</summary>
        internal string LastFloor => changes.Count == 0 ? null : FloorOf(changes[changes.Count - 1]);
        private static string FloorOf(DungeonDraftCommand change) => change.FineRoomContent?.FloorInstanceId ?? change.FineBuilding.FloorInstanceId;
        /// <summary>What still keeps the whole draft from being saved: a hallway is missing, or adventurers could not pass.</summary>
        internal string Obstacle { get; private set; }
        /// <summary>The draft as a whole can be shown and saved with its contents. False while something that was built is unfinished.</summary>
        internal bool IsComplete => BuildingSteps.Length == 0 || drafted != null;
        /// <summary>Nothing but mana can still keep the draft from being saved. Mana is asked again in the review before a save.</summary>
        internal bool MayBeSaved => Obstacle == null || Obstacle == MonsterRecoveryRules.Insufficient || Obstacle == Economy.StructuralEconomyService.InsufficientReason;
        /// <summary>Where the contents of rooms stand in a layout that is still being built.</summary>
        internal IReadOnlyDictionary<string, IReadOnlyList<FineCell>> FootprintsIn(DetachedCanonicalSpatialSaveState layout) =>
            FineNativeRoomContent.WithRooms(layout, live.Latest.Placements, context);
        /// <summary>The dungeon with the draft, and the change that is only tried out, if any.</summary>
        internal FineNativeRoomContent.Effect Candidate { get; private set; }
        internal Economy.StructuralEconomyPreview Quote { get; private set; }
        internal FineRoomContentIntent Proposal { get; private set; }
        internal string Reason { get; private set; }
        /// <summary>The draft on disk cannot be read or belongs to another state of the dungeon. It can only be discarded.</summary>
        internal bool Unreadable { get; private set; }
        internal bool Calculating => asked != null;
        internal FineLiveDungeon.PlayerAction Saving { get; private set; }

        /// <summary>One assignment as the draft leaves it, without a change that is only tried out.</summary>
        internal FineNativeRoomContent.Placement Placement(string assignment) =>
            Placements.SingleOrDefault(item => item.AssignmentId == assignment);
        internal IReadOnlyList<FineNativeRoomContent.Placement> Placements =>
            drafted?.Placements ?? live.Latest.Placements ?? Array.Empty<FineNativeRoomContent.Placement>();
        internal DetachedCanonicalSpatialSaveState Spatial => drafted?.Spatial ?? live.Latest.Runtime.validatedCanonicalSpatialState;
        internal CorridorContentAuthority Corridors => drafted?.Corridors ?? live.Latest.Runtime.corridorContent;
        internal IReadOnlyDictionary<string, IReadOnlyList<FineCell>> Footprints => drafted?.Footprints ?? live.Latest.Footprints;
        private FineNativeRoomContent.Effect drafted;
        private Economy.StructuralEconomyPreview draftedQuote;

        private FileDungeonDraftStore Open() =>
            new FileDungeonDraftStore(path, files, limits, live.Latest.Layout, context.FineRecoveryDigest);

        // What is on disk is the truth: after a failed or uncertain write the draft is read again.
        private void Load()
        {
            changes.Clear(); joined.Clear(); proposedStep = null;
            journal = null; acknowledged = null; drafted = null; draftedQuote = null; Candidate = null; Quote = null; Proposal = null; Obstacle = null;
            Unreadable = false; Reason = null; asked = null;
            store = Open();
            try
            {
                acknowledged = store.Read();
                if (acknowledged == null) return;
                journal = DungeonDraftFormat.Parse(acknowledged);
                if (journal.Commands.Any(command => command.Kind != DungeonDraftCommandKind.FineRoomContent &&
                    command.Kind != DungeonDraftCommandKind.FineBuilding)) throw new IOException();
                changes.AddRange(journal.Commands.Select(command => command.Copy()));
                joined.UnionWith(FineDraftActions.Joined(changes));
                Ask(null);
            }
            catch (Exception error) when (error is IOException || error is ArgumentException)
            {
                changes.Clear(); journal = null; acknowledged = null;
                Unreadable = true; Reason = TransactionalDungeonDraft.RecoveryFailedReason;
            }
        }

        private void Ask(FineRoomContentIntent proposal, DungeonDraftCommand step = null, DungeonDraftCommand[] with = null)
        {
            Proposal = proposal?.Copy();
            proposedStep = step;
            assumed = with ?? Array.Empty<DungeonDraftCommand>();
            Candidate = null; Quote = null;
            var all = changes.Concat(assumed).Concat(Proposed()).Select((change, index) => Numbered(change, index + 1L)).ToArray();
            asked = all.Length == 0 ? null : live.Preview(all);
            if (all.Length == 0) { drafted = null; draftedQuote = null; Obstacle = null; }
        }

        // The change that is tried out, and before it the building step that makes it possible, if any.
        private IEnumerable<DungeonDraftCommand> Proposed()
        {
            long sequence = changes.Count;
            if (proposedStep != null) yield return FineBuildingIntent.From(proposedStep).Command(++sequence);
            if (Proposal != null) yield return Proposal.Command(++sequence);
        }

        /// <summary>Takes finished answers of the running dungeon. True when something to show changed.</summary>
        internal bool Poll()
        {
            if (asked == null || !asked.Done) return false;
            var answer = asked;
            asked = null;
            Reason = answer.Reason;
            Candidate = answer.Effect;
            Quote = Economy.StructuralEconomyService.Combine(answer.Quotes);
            ProposalRefund = Proposal == null ? 0 : answer.Quotes?[answer.Quotes.Length - 1].Refund ?? 0;
            if (Proposal != null) return true;
            Obstacle = answer.Reason ?? answer.Obstacle;
            if (answer.Effect != null) { drafted = answer.Effect; draftedQuote = Quote; }
            else if (BuildingSteps.Length > 0) { drafted = null; draftedQuote = null; }
            return true;
        }

        /// <summary>Tries a change out on top of the draft. The answer follows through <see cref="Poll"/>.</summary>
        internal bool Preview(FineRoomContentIntent change)
        {
            if (Unreadable || Saving != null || change?.HasExactPayload != true) { Reason = TransactionalDungeonDraft.InvalidReason; return false; }
            Reason = null;
            Ask(change);
            return true;
        }

        /// <summary>
        /// Tries out moving something the player owns to an exact place, wherever it is now. <paramref name="displaced"/> are the
        /// items that the building of this draft left without a hallway. One of them can be moved directly, in the same way.
        /// </summary>
        internal bool PreviewMove(string assignment, string floorId, FineDraftLocation destination, IReadOnlyCollection<string> displaced = null)
        {
            var item = Placement(assignment);
            if (Unreadable || Saving != null || item == null || destination == null) { Reason = TransactionalDungeonDraft.InvalidReason; return false; }
            var waiting = (displaced ?? Array.Empty<string>()).Where(id => !Released(id)).ToArray();
            bool placed = changes.Any(value => (value.FineRoomContent as FineRoomCustodyIntent)?.Redeployments.Any(one => one.AssignmentId == assignment) == true);
            // Its new place is only known once every hallway and everything in them is settled.
            if (placed && drafted == null) { Reason = FineNativeBootstrap.ChangeWithoutPlaceReason; return false; }
            bool homeless = !placed && !item.InCustody && (Released(assignment) || waiting.Contains(assignment));
            var change = homeless ? new FineRoomCustodyIntent { Redeployments = new[] {
                new FineRoomRedeployment { AssignmentId = assignment, Location = destination } } } :
                FineDraftActions.Move(item, floorId, destination, RemovalIdentity);
            Forget();
            if (change == null) return false;
            change.FloorInstanceId = floorId; change.PriceIdentity = PriceIdentity;
            if (!change.HasExactPayload) { Reason = TransactionalDungeonDraft.InvalidReason; return false; }
            Reason = null;
            DungeonDraftCommand Release(string id) => FineDraftActions.Release(Placement(id).FloorInstanceId, id);
            Ask(change, waiting.Contains(assignment) ? Release(assignment) : null, waiting.Where(id => id != assignment)
                .Select(id => FineBuildingIntent.From(Release(id)).Command(1)).ToArray());
            return true;
        }

        private bool Released(string assignment) => BuildingSteps.Any(step => step.RouteRenovation?.Kind ==
            StructuralRouteRenovationKind.ReturnCorridorContent && step.RouteRenovation.TargetId == assignment);

        /// <summary>The steps that add a room to the building draft automatically. Places where adventurers can pass the contents come first.</summary>
        internal AutomaticRoomPlan PlanRoom(TransactionalDungeonDraft building, AutomaticRoomRequest request) => building.PlanRoom(request, candidate =>
            FineNativeRoomContent.KeepsWay(live.Latest.Runtime.validatedCanonicalSpatialState, candidate, live.Latest.Placements,
                request.FloorInstanceId, context));

        /// <summary>Drops the change that is only tried out.</summary>
        internal void Forget()
        {
            if (Saving != null || Unreadable || Proposal == null) return;
            Reason = null; Proposal = null; proposedStep = null; asked = null;
            Candidate = drafted; Quote = draftedQuote;
            if (drafted == null) Ask(null);
        }

        /// <summary>Asks again what the draft would do now, for the review before a save.</summary>
        internal bool Refresh()
        {
            if (Saving != null || Unreadable || Proposal != null || changes.Count == 0) return false;
            Reason = null;
            Ask(null);
            return true;
        }

        /// <summary>Puts the change that was tried out into the draft. True when it is on disk.</summary>
        internal bool Accept()
        {
            if (Saving != null || asked != null || Candidate == null || Proposal == null) return false;
            var accepted = Candidate;
            bool built = proposedStep != null || assumed.Length > 0;
            if (!Add(Proposed().ToArray())) return false;
            assumed = Array.Empty<DungeonDraftCommand>();
            Proposal = null; proposedStep = null; drafted = accepted; draftedQuote = Quote; Reason = null;
            // A change of contents can clear a way that building had closed.
            if (Obstacle != null || built) Ask(null);
            return true;
        }

        // One action of the player: everything of it is on disk, or nothing.
        private bool Add(DungeonDraftCommand[] action)
        {
            int before = changes.Count;
            if (!Write(changes.Concat(action).ToArray()))
            {
                // What could be written of it goes again. The reason of the failure stays.
                string reason = Reason;
                if (!Unreadable && changes.Count > before) Keep(before);
                Reason = reason;
                return false;
            }
            changes.AddRange(action);
            joined.UnionWith(Enumerable.Range(before + 1, action.Length - 1));
            return true;
        }

        /// <summary>Puts building that the building rules have accepted into the draft, as one action. True when it is on disk.
        /// What the whole draft does then follows through <see cref="Poll"/>.</summary>
        internal bool Build(params DungeonDraftCommand[] steps)
        {
            if (Saving != null || Unreadable || steps.Length == 0) return false;
            Forget();
            if (!Add(steps.Select((step, index) => FineBuildingIntent.From(step).Command(changes.Count + index + 1L)).ToArray())) return false;
            Reason = null;
            Ask(null);
            return true;
        }

        /// <summary>Lets the building draft of the current game write its steps into this draft.</summary>
        internal IDungeonDraftStore BuildingStore() => new Steps(this);

        private sealed class Steps : IDungeonDraftStore
        {
            private readonly FineRoomEditor editor;
            internal Steps(FineRoomEditor editor) { this.editor = editor; }
            public bool OutcomeUnknown => false;
            // Read and deleted only as a part of the whole draft.
            public byte[] Read() => null;
            public bool Delete(byte[] expected) => false;
            public bool Write(byte[] expected, byte[] next) => editor.Build(DungeonDraftFormat.Parse(next).Commands.Last());
        }

        private bool Write(DungeonDraftCommand[] next)
        {
            if (journal == null)
            {
                var empty = new DungeonDraftJournal { FormatVersion = FineSuccessorRegistry.DraftJournal, DraftId = Guid.NewGuid().ToString("N"),
                    BaselineFingerprint = live.Latest.Layout, RuleIdentity = context.FineRecoveryDigest, Commands = Array.Empty<DungeonDraftCommand>() };
                byte[] first = DungeonDraftFormat.Encode(empty);
                if (!store.Write(null, first)) return Failed(TransactionalDungeonDraft.PendingReason);
                journal = empty; acknowledged = first;
            }
            // The store takes one more change at a time.
            for (int count = journal.Commands.Length + 1; count <= next.Length; count++)
            {
                var longer = new DungeonDraftJournal { FormatVersion = journal.FormatVersion, DraftId = journal.DraftId,
                    BaselineFingerprint = journal.BaselineFingerprint, RuleIdentity = journal.RuleIdentity, PrefixSequence = count,
                    Commands = next.Take(count).Select((change, index) => Numbered(change, index + 1L)).ToArray() };
                byte[] bytes = DungeonDraftFormat.Encode(longer);
                if (!store.Write(acknowledged, bytes)) return Failed(TransactionalDungeonDraft.PendingReason);
                journal = longer; acknowledged = bytes;
            }
            return true;
        }

        private static DungeonDraftCommand Numbered(DungeonDraftCommand change, long sequence)
        {
            var copy = change.Copy();
            copy.Sequence = sequence;
            return copy;
        }

        private bool Failed(string reason) { Load(); Reason = reason; return false; }

        /// <summary>Takes the last action out of the draft, with every change that belongs to it.</summary>
        internal bool Undo()
        {
            if (Saving != null || Unreadable || changes.Count == 0) return false;
            int count = changes.Count - 1;
            while (count > 0 && joined.Contains(count)) count--;
            return Keep(count);
        }

        private bool Keep(int count)
        {
            var kept = changes.Take(count).ToArray();
            if (!store.Delete(acknowledged)) return Failed(TransactionalDungeonDraft.DeleteFailedReason);
            journal = null; acknowledged = null; changes.Clear(); drafted = null; draftedQuote = null;
            if (kept.Length > 0 && !Write(kept)) return false;
            changes.AddRange(kept);
            joined.RemoveWhere(index => index >= count);
            Reason = null;
            Ask(null);
            return true;
        }

        /// <summary>Removes the whole draft. A draft that cannot be read is removed as well.</summary>
        internal bool Discard()
        {
            if (Saving != null) return false;
            bool deleted = Unreadable
                ? new FileDungeonDraftStore(path, files, limits).Delete(null) // The bounded cleanup of owned draft files.
                : acknowledged == null || store.Delete(acknowledged);
            if (!deleted) return Failed(TransactionalDungeonDraft.DeleteFailedReason);
            Load();
            return true;
        }

        /// <summary>Saves the draft as one player action. The dungeon deletes the draft when the save is on disk.</summary>
        internal FineLiveDungeon.PlayerAction Save(GateEvaluationInput permission)
        {
            if (Saving != null || Unreadable || changes.Count == 0) return null;
            return Saving = live.Request(FineNativeBootstrap.PlayerActionKind.RoomContent, acknowledged, store, permission);
        }

        /// <summary>After an action that was not saved, the draft is still there and stays editable.</summary>
        internal void ResumeAfterFailure()
        {
            if (Saving == null) return;
            string reason = Saving.State == FineLiveDungeon.ActionState.Refused ? Saving.Reason : Saving.MessageKey;
            Saving = null;
            Load();
            Reason = reason;
        }
    }
}
