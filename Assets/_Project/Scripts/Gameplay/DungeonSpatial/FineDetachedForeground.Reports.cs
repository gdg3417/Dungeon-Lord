using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // What adventurers tell about the dungeon, and what follows from it for the next party.
    internal sealed partial class FineDetachedForeground
    {
        /// <summary>What the panel shows of the reports. It uses only what somebody has told, like the choice of the visitors.</summary>
        internal sealed class ToldDungeon
        {
            internal int Returned, Traps, Loot, MissingLevel, ExpectedLowest, ExpectedHighest;
            // The strongest monster that is told of. No kind: nobody has told of one.
            internal string StrongestKind;
            internal int StrongestLevel, StrongestCertainty; // In percent.
        }

        // Everything that stands on a floor now, open or closed. What is told of a closed floor stays known.
        private Dictionary<string, DungeonThing> ThingsNow(State state) =>
            openFloors.SelectMany(floor => ThingsOn(floor, state.Continuity)).Concat(ThingsOnClosedFloors(state)).ToDictionary(thing => thing.Id, StringComparer.Ordinal);

        // A closed floor has no plan to play on, so its things come from the layout.
        private IEnumerable<DungeonThing> ThingsOnClosedFloors(State state)
        {
            var floors = state.Runtime.validatedCanonicalSpatialState?.Floors ?? Array.Empty<SavedSpatialFloor>();
            foreach (var floor in floors.Where(item => openFloors.All(open => open.Floor != item.FloorInstanceId)))
            {
                foreach (var item in floor.RoomContents.Assignments)
                    if (item.CategoryId != MvpDungeonPlacementIds.MonsterCategoryId) yield return new DungeonThing(item.AssignmentId, floor.FloorInstanceId, item.OptionId, 0);
                    else if (state.Continuity.Find(item.AssignmentId) is MonsterContinuityRecord monster)
                        yield return new DungeonThing(item.AssignmentId, floor.FloorInstanceId, monster.ProfileOf(item.OptionId), monster.Level);
                foreach (var item in (state.Runtime.corridorContent?.Assignments ?? Array.Empty<CorridorContentAssignment>()).Where(item => item.FloorInstanceId == floor.FloorInstanceId))
                    yield return new DungeonThing(item.AssignmentId, floor.FloorInstanceId, item.OptionId, 0);
            }
        }

        private static IEnumerable<DungeonThing> ThingsOn(Visit floor, MonsterContinuityState monsters) =>
            floor.Defenders.Where(defender => monsters.Find(defender.Assignment) != null).Select(defender => new DungeonThing(defender.Assignment, floor.Floor,
                    monsters.Find(defender.Assignment).ProfileOf(defender.Option), monsters.Find(defender.Assignment).Level))
                .Concat(floor.Deployments.Select(trap => new DungeonThing(trap.Owner.AssignmentId, floor.Floor, trap.Owner.OptionId, 0)))
                .Concat(floor.Loot.Select(node => new DungeonThing(node.Assignment, floor.Floor, node.Option, 0)));

        private int LootValue(string option) => MvpPlacementEffectsResolver.ResolvePlacements(new[] {
            new MvpDungeonPlacementEntry(MvpDungeonPlacementIds.LootNodeCategoryId, option, 0) }, inputs.Configuration).LootBonus;

        private FloorTalk[] Talk(State state) => state.Reports.Describe(openFloors.Select(floor => floor.Floor).ToArray(), ThingsNow(state), inputs.Progression, LootValue);

        // Whether a party that came after this visit has already left or fallen.
        private static bool LaterEnded(State state, int visit) => state.Runtime.runHistory.NextRunSequence - 1 - visit >
            state.Expeditions.Values.Count(party => party.Sequence > visit && !party.RetiredAt.IsInitialized);

        // At the end of a party, while it still knows how it found the dungeon.
        private void TellReports(State state, Expedition party, bool lost)
        {
            var floors = party.Floors.Take(party.FloorOrdinal + 1).ToArray();
            var met = lost ? null : floors.SelectMany(floor => ThingsOn(floor, party.Admitted)).Where(thing => party.ReachedAssignments.Contains(thing.Id));
            state.Reports = state.Reports.After(party.Sequence, party.Roster.Members.Max(member => member.Level), met,
                floors.Select(floor => floor.Floor).ToArray(), ThingsNow(state), LaterEnded(state, party.Sequence), inputs.Progression.Visitors);
        }

        internal DungeonReports Reports => confirmed.Reports;

        internal ToldDungeon ObserveToldDungeon()
        {
            if (openFloors.Length == 0) return null;
            var now = ThingsNow(confirmed);
            var reports = confirmed.Reports;
            var expected = inputs.Progression.Visitors.Expected(inputs.Progression.Visitors.Shares(Talk(confirmed), reports.Returned));
            var open = new HashSet<string>(openFloors.Select(floor => floor.Floor), StringComparer.Ordinal);
            var told = reports.Things.Select(item => item.Thing).Where(thing => open.Contains(thing.Floor)).ToArray();
            var strongest = openFloors.Select(floor => reports.Strongest(floor.Floor, now, inputs.Progression)).Where(item => item.HasValue)
                .Select(item => item.Value).OrderByDescending(item => item.Danger * item.Certainty).ThenByDescending(item => item.Danger).ToArray();
            return new ToldDungeon {
                Returned = reports.Returned, Traps = told.Count(thing => DungeonReports.IsTrap(thing.Kind)),
                Loot = told.Where(thing => DungeonReports.IsLoot(thing.Kind)).Sum(thing => LootValue(thing.Kind)),
                MissingLevel = reports.MissingLevel, ExpectedLowest = expected.Lowest, ExpectedHighest = expected.Highest,
                StrongestKind = strongest.Length == 0 ? null : strongest[0].Thing.Kind, StrongestLevel = strongest.Length == 0 ? 0 : strongest[0].Thing.Level,
                StrongestCertainty = strongest.Length == 0 ? 0 : strongest[0].Certainty * 100 / VisitorRules.Certain
            };
        }

#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
        /// <summary>For a play test: so many parties have returned and told everything as it stands now. 0: nobody knows the dungeon.</summary>
        internal void SetPreviewReports(int returned)
        {
            RequireIdle();
            var values = inputs.Progression.Visitors.Values;
            if (owner != null || returned < 0 || returned > values.MaximumReports || !ProcessedThrough.Equals(AcceptedThrough)) throw new InvalidOperationException(Invalid);
            var next = confirmed.Fork();
            next.Reports = returned == 0 ? new DungeonReports(Array.Empty<(DungeonThing, int)>(), 0, 0, next.Reports.LostVisit, next.Reports.LostLevel) :
                new DungeonReports(openFloors.SelectMany(floor => ThingsOn(floor, next.Continuity)).OrderBy(thing => thing.Id, StringComparer.Ordinal).Take(values.MaximumThings)
                    .Select(thing => (thing, Math.Min(returned, values.CertaintyPerMille.Length))), returned, 0, next.Reports.LostVisit, next.Reports.LostLevel);
            confirmed = next;
        }
#endif

        private static byte[] ReportsBytes(DungeonReports reports) => RunCheckpointCodec.Bytes(reports.Write);
    }
}
