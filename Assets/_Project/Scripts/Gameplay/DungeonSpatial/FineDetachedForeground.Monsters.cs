using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.RunSimulation;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Monsters that walk (owner decision 2026-12-23; Monster-Movement-Design-2026-12-23.md). A monster walks to an adventurer
    // that it notices in its own room, and back to its post after the fight. It never leaves its room and never follows a party
    // that is on its way out.
    internal sealed partial class FineDetachedForeground
    {
        private const string PostPrefix = "/";

        // How far each kind of monster notices, the tries on a blocked way back, and the time between two of them.
        private readonly Dictionary<string, FineAttackProfile> notice;
        private readonly int returnTries;
        private readonly long returnWait;
        // How long a party that cannot do anything waits for monsters that still walk.
        private readonly long patience;

        private FineAttackProfile SightOf(string id, string kind) =>
            new FineAttackProfile(FineDeliveryKind.Manifested, rows.Single(row => row.Id == id && row.Kind == kind).Values[0], 1, 1);

        // ---- While adventurers are on the floor -------------------------------------------------------------

        // Asked again at every decision and never remembered, so a dungeon that was saved and opened goes the same ways.
        private void WalkMonsters(Expedition expedition, List<FineMotion.Request> requests)
        {
            if (!automaticMovement || expedition.RetreatRequired || expedition.Floor.Defenders.Length == 0) return;
            var visit = expedition.Floor;
            var floor = visit.Geometry;
            string run = RunSimulationService.RunId(expedition.Sequence) + PostPrefix;
            var bodies = expedition.Motion.InspectCommitted();
            var monsters = bodies.Where(body => !body.Adventurer).ToDictionary(body => body.Id, StringComparer.Ordinal);
            if (monsters.Count == 0) return;
            var party = bodies.Where(body => body.Adventurer).ToArray();
            // Where each body stands, and where it is going to in the middle of a step or because it was asked to just now.
            var claims = expedition.Motion.Claims();
            foreach (var request in requests) Claim(claims, bodies.Single(body => body.Id == request.Id), request);
            Dictionary<string, int> heights = null;
            foreach (var room in visit.Defenders.GroupBy(defender => defender.Station, StringComparer.Ordinal))
            {
                var visitors = party.Where(actor => actor.Mask.At(actor.Anchor).Any(cell => floor.Region(cell) == room.Key)).ToArray();
                var fight = expedition.Combat?.NextRoundAt != null && expedition.Combat.Room == room.Key ? expedition.Combat : null;
                // Also for somebody who stands directly in front of the door. Neither side sees the other from there, so a
                // monster close behind the door would keep both waiting.
                var doors = party.SelectMany(actor => BehindTheDoor(floor, actor, room.Key)).ToHashSet();
                foreach (var defender in room)
                {
                    string id = run + defender.Assignment;
                    if (!monsters.TryGetValue(id, out var body) || expedition.Motion.InFlight(id)) continue;
                    if (visitors.Length == 0 && doors.Count == 0 && body.Anchor.Equals(defender.Anchor)) continue;
                    var way = NextStep(id, defender, body);
                    if (!way.HasValue) continue;
                    var direction = FineWalkGrid.Directions[way.Value.First];
                    var request = new FineMotion.Request(id, direction.X, direction.Y);
                    requests.Add(request);
                    Claim(claims, body, request);
                }

                FineWalkGrid.Way? NextStep(string id, Defender defender, FineMotion.ActorDefinition body)
                {
                    var grid = floor.GridFor(body.Mask);
                    var own = body.Mask.At(body.Anchor).ToArray();
                    var blocked = new bool[grid.Count];
                    foreach (var claim in claims)
                        if (claim.Key != id) grid.Block(blocked, claim.Value);
                    if (doors.Count != 0)
                    {
                        // One adventurer always finds room directly behind the door (review 2, B1).
                        var kept = new bool[grid.Count];
                        grid.Block(kept, doors);
                        if (kept[grid.Index(body.Anchor)])
                            return grid.Find(body.Anchor, room.Key, blocked, place => !kept[place]);
                        for (int place = 0; place < kept.Length; place++) blocked[place] |= kept[place];
                    }
                    var sight = notice[defender.Option];
                    var noticed = visitors.Where(actor => Near(own, actor, sight.ReachQuarterFeet) &&
                        FineDelivery.TrySelectPair(floor, sight, own, actor.Mask.At(actor.Anchor), NoBodyOcclusion, out _, visit.Solid) ||
                        fight?.CanStrike(actor.Id, id) == true).ToArray();
                    if (noticed.Length == 0)
                    {
                        // During a fight it waits. A loot node may hide its target for a moment (review 2, B2).
                        if (fight != null || body.Anchor.Equals(defender.Anchor)) return null;
                        int post = grid.Index(defender.Anchor);
                        return blocked[post] ? null : grid.Find(body.Anchor, room.Key, blocked, place => place == post);
                    }
                    var attack = AttackProfile(expedition.ProfileOf(defender));
                    heights ??= bodies.ToDictionary(item => item.Id, item => ActorHeight(item.Adventurer
                        ? expedition.Roster.Members.Single(member => member.Id == item.Id).ClassId
                        : expedition.ProfileOf(visit.Defenders.Single(other => run + other.Assignment == item.Id))), StringComparer.Ordinal);
                    // Only somebody who is completely in the room can be struck (`FineActualCombat.Eligible`).
                    var targets = noticed.Where(actor => attack.TargetHeightQuarterFeet <= heights[actor.Id] &&
                        floor.ContainsStationBody(room.Key, actor.Mask.At(actor.Anchor))).ToArray();
                    Dictionary<FineCell, int>[] between = null;
                    bool Strikes(int place)
                    {
                        var cells = body.Mask.At(grid.At(place)).ToArray();
                        for (int t = 0; t < targets.Length; t++)
                        {
                            if (!Near(cells, targets[t], attack.ReachQuarterFeet)) continue;
                            between ??= new Dictionary<FineCell, int>[targets.Length];
                            if (between[t] == null)
                            {
                                between[t] = new Dictionary<FineCell, int>();
                                foreach (var other in bodies)
                                    if (other.Id != id && other.Id != targets[t].Id && !Friendly(attack, body, other))
                                        foreach (var cell in other.Mask.At(other.Anchor)) between[t][cell] = heights[other.Id];
                            }
                            if (FineDelivery.TrySelectPair(floor, attack, cells, targets[t].Mask.At(targets[t].Anchor), between[t], out _, visit.Solid)) return true;
                        }
                        return false;
                    }
                    int here = grid.Index(body.Anchor);
                    if (Strikes(here)) return null;
                    var seen = new List<FineWalkGrid.Way>();
                    var found = grid.Find(body.Anchor, room.Key, blocked, Strikes, seen);
                    if (found.HasValue) return found;
                    // No place to strike from is free. It goes as near as it can and waits there.
                    long best = Away(here);
                    foreach (var place in seen)
                    {
                        long away = Away(place.Place);
                        if (away >= best) continue;
                        best = away;
                        found = place;
                    }
                    return found;

                    long Away(int place)
                    {
                        var cells = body.Mask.At(grid.At(place)).ToArray();
                        return noticed.Min(actor => Gap(cells, actor.Mask.At(actor.Anchor).ToArray()));
                    }
                }
            }
        }

        private static void Claim(Dictionary<string, HashSet<FineCell>> claims, FineMotion.ActorDefinition body, FineMotion.Request request) =>
            claims[body.Id].UnionWith(body.Mask.At(body.Anchor.Offset(request.Dx, request.Dy)));

        // The square of the distance between two bodies, in feet.
        private static long Gap(IReadOnlyCollection<FineCell> from, IReadOnlyCollection<FineCell> to)
        {
            long best = long.MaxValue;
            foreach (var a in from)
            foreach (var b in to)
            {
                long x = (long)a.X - b.X, y = (long)a.Y - b.Y;
                best = Math.Min(best, x * x + y * y);
            }
            return best;
        }

        private static bool Near(IReadOnlyCollection<FineCell> from, FineMotion.ActorDefinition to, int reachQuarterFeet) =>
            16 * Gap(from, to.Mask.At(to.Anchor).ToArray()) <= (long)reachQuarterFeet * reachQuarterFeet;

        // The cells directly inside a door that an adventurer needs who stands in it, or one step in front of it.
        private static IEnumerable<FineCell> BehindTheDoor(FineFloorGeometry floor, FineMotion.ActorDefinition actor, string room)
        {
            if (actor.Mask.At(actor.Anchor).All(cell => floor.Region(cell) == room)) yield break;
            var grid = floor.GridFor(actor.Mask);
            int span = Math.Max(actor.Mask.Offsets.Max(cell => cell.X) - actor.Mask.Offsets.Min(cell => cell.X),
                actor.Mask.Offsets.Max(cell => cell.Y) - actor.Mask.Offsets.Min(cell => cell.Y)) + 1;
            for (int d = 0; d < FineWalkGrid.Directions.Length; d++)
            {
                var anchor = actor.Anchor;
                for (int step = 0; step < span && grid.CanStep(grid.Index(anchor), d); step++)
                {
                    anchor = anchor.Offset(FineWalkGrid.Directions[d].X, FineWalkGrid.Directions[d].Y);
                    if (grid.Region(grid.Index(anchor)) != room) continue;
                    foreach (var cell in actor.Mask.At(anchor)) yield return cell;
                    break;
                }
            }
        }

        // ---- While nobody is on the floor -------------------------------------------------------------------

        // The way back of the monsters of one room, from the moment the floor became empty. It follows from the places at that
        // moment alone, so no save holds it, and it can be asked for any later moment.
        private sealed class WayBack
        {
            internal string Question;
            internal FineOuterTime Start;
            internal Dictionary<string, FineCell> From;
            internal readonly Dictionary<string, List<(long Due, FineCell After)>> Steps =
                new Dictionary<string, List<(long Due, FineCell After)>>(StringComparer.Ordinal);

            internal FineCell PlaceOf(string monster, FineOuterTime at)
            {
                var place = From[monster];
                if (!Steps.TryGetValue(monster, out var steps)) return place;
                long now = at.ElapsedSince(Start);
                foreach (var step in steps)
                {
                    if (step.Due > now) break;
                    place = step.After;
                }
                return place;
            }
        }

        // Remembered answers. They follow from the state, so nothing depends on whether they are here.
        private Dictionary<string, WayBack> waysBack = new Dictionary<string, WayBack>(StringComparer.Ordinal);

        private static FineCell Corner(FineFloorGeometry floor, string room)
        {
            int left = int.MaxValue, bottom = int.MaxValue;
            for (int x = floor.Lowest.X; x <= floor.Highest.X; x += FineProjection.Scale)
            for (int y = floor.Lowest.Y; y <= floor.Highest.Y; y += FineProjection.Scale)
            {
                if (floor.Region(new FineCell(x, y)) != room) continue;
                left = Math.Min(left, x); bottom = Math.Min(bottom, y);
            }
            return left == int.MaxValue ? throw new InvalidOperationException(Invalid) : new FineCell(left, bottom);
        }

        private static bool Lives(MonsterContinuityState monsters, string assignment)
        {
            var record = monsters.Records.SingleOrDefault(row => row.AssignmentId == assignment);
            return record != null && record.Health > 0 && !record.RevivalRequired;
        }

        private static IEnumerable<Defender> InRoom(Visit visit, string room) => visit.Defenders.Where(defender => defender.Station == room);

        private static string[] RoomsWithWalkers(State state, Visit visit) => state.Away.Count == 0 ? Array.Empty<string>() :
            visit.Defenders.Where(defender => state.Away.ContainsKey(defender.Assignment)).Select(defender => defender.Station).Distinct(StringComparer.Ordinal).ToArray();

        // Where every living monster of one room stands at a moment, on a floor without adventurers.
        private Dictionary<string, FineCell> Places(State state, Visit visit, string room, FineOuterTime at)
        {
            var living = InRoom(visit, room).Where(defender => Lives(state.Continuity, defender.Assignment)).ToArray();
            if (!living.Any(defender => state.Away.ContainsKey(defender.Assignment)))
                return living.ToDictionary(defender => defender.Assignment, defender => defender.Anchor, StringComparer.Ordinal);
            var back = WayBackOf(state, visit, room, living);
            return living.ToDictionary(defender => defender.Assignment, defender => back.PlaceOf(defender.Assignment, at), StringComparer.Ordinal);
        }

        private WayBack WayBackOf(State state, Visit visit, string room, Defender[] living)
        {
            string question = FloorIdentity(visit) + "|" + string.Join("|", living.Select(defender => state.Away.TryGetValue(defender.Assignment, out var away)
                ? defender.Assignment + ":" + away.Place.X + ":" + away.Place.Y + ":" + away.At.Milliseconds + ":" + away.At.SubMillisecond : defender.Assignment));
            string key = visit.Floor + PostPrefix + room;
            if (waysBack.TryGetValue(key, out var known) && known.Question == question) return known;
            return waysBack[key] = WalkBack(state, visit, room, living, question);
        }

        private WayBack WalkBack(State state, Visit visit, string room, Defender[] living, string question)
        {
            var corner = Corner(visit.Geometry, room);
            var back = new WayBack { Question = question,
                Start = living.Where(defender => state.Away.ContainsKey(defender.Assignment)).Select(defender => state.Away[defender.Assignment].At).First(),
                From = living.ToDictionary(defender => defender.Assignment, defender => state.Away.TryGetValue(defender.Assignment, out var away)
                    ? corner.Offset(away.Place.X, away.Place.Y) : defender.Anchor, StringComparer.Ordinal) };
            string run = room + PostPrefix;
            var motion = new FineMotion(visit.Geometry, living.Select(defender => DefenderBody(visit, defender, room, back.From[defender.Assignment], 1)),
                timing[0], timing[1], timing[4]);
            bool Home(Defender defender) => motion.Position(run + defender.Assignment).Equals(defender.Anchor);

            int tries = returnTries, next = 0;
            // While one monster is helped, the others keep its way free.
            Defender helped = null;
            HashSet<FineCell> lane = null;
            // Every monster crosses the room a few times at most. The number only guards against walking for ever.
            long budget = (long)visit.Geometry.GridFor(living[0].Mask).Count * living.Length * (returnTries + 1);
            while (budget-- > 0)
            {
                if (helped != null && Home(helped)) { helped = null; lane = null; }
                var claims = motion.Claims();
                var requests = new List<FineMotion.Request>();
                foreach (var defender in living)
                {
                    string id = run + defender.Assignment;
                    if (motion.InFlight(id)) continue;
                    var place = motion.Position(id);
                    var grid = visit.Geometry.GridFor(defender.Mask);
                    bool yields = lane != null && defender != helped;
                    if (!yields && Home(defender)) continue;
                    var blocked = new bool[grid.Count];
                    foreach (var claim in claims) if (claim.Key != id) grid.Block(blocked, claim.Value);
                    FineWalkGrid.Way? way;
                    if (yields)
                    {
                        var kept = new bool[grid.Count];
                        grid.Block(kept, lane);
                        if (!kept[grid.Index(place)]) continue;
                        way = grid.Find(place, room, blocked, to => !kept[to]);
                    }
                    else
                    {
                        int post = grid.Index(defender.Anchor);
                        way = blocked[post] ? null : grid.Find(place, room, blocked, to => to == post);
                    }
                    if (!way.HasValue) continue;
                    var direction = FineWalkGrid.Directions[way.Value.First];
                    var request = new FineMotion.Request(id, direction.X, direction.Y);
                    requests.Add(request);
                    claims[id].UnionWith(defender.Mask.At(place.Offset(direction.X, direction.Y)));
                }
                motion.Start(requests);
                if (motion.NextTransitionAt is long due)
                {
                    foreach (var arrival in motion.CompleteTransitionsAt(due))
                    {
                        string monster = arrival.Id.Substring(run.Length);
                        if (!back.Steps.TryGetValue(monster, out var steps)) back.Steps.Add(monster, steps = new List<(long Due, FineCell After)>());
                        steps.Add((due, arrival.After));
                    }
                    continue;
                }
                // Nobody can move. The help did not work, or somebody needs it.
                if (lane != null) { helped = null; lane = null; continue; }
                var stuck = living.Where(defender => !Home(defender)).ToArray();
                if (stuck.Length == 0 || tries-- == 0) break;
                motion.ReachDecisionTime(checked(motion.Now + returnWait));
                helped = stuck[next++ % stuck.Length];
                lane = Lane(visit.Geometry.GridFor(helped.Mask), helped, motion.Position(run + helped.Assignment), room);
                if (lane == null) helped = null;
            }
            return back;
        }

        // The cells of the shortest way to the post, as if nobody stood in it.
        private static HashSet<FineCell> Lane(FineWalkGrid grid, Defender defender, FineCell from, string room)
        {
            int post = grid.Index(defender.Anchor);
            var cells = new HashSet<FineCell>();
            while (!from.Equals(defender.Anchor))
            {
                var way = grid.Find(from, room, null, place => place == post);
                if (!way.HasValue) return null;
                from = from.Offset(FineWalkGrid.Directions[way.Value.First].X, FineWalkGrid.Directions[way.Value.First].Y);
                cells.UnionWith(defender.Mask.At(from));
            }
            return cells;
        }

        // ---- Coming and going --------------------------------------------------------------------------------

        // The places that can be kept: inside the room, on free ground, and not on another monster. Anybody else is at its post.
        // Posts never touch each other, so this always ends well.
        private static void DropImpossible(Visit visit, string room, MonsterContinuityState monsters, Dictionary<string, FineCell> places)
        {
            var living = InRoom(visit, room).Where(defender => Lives(monsters, defender.Assignment)).ToArray();
            foreach (string gone in places.Keys.Where(id => living.All(defender => defender.Assignment != id)).ToArray()) places.Remove(gone);
            foreach (var defender in living)
                if (places.TryGetValue(defender.Assignment, out var place))
                {
                    var grid = visit.Geometry.GridFor(defender.Mask);
                    if (!grid.TryIndex(place, out int index) || grid.Region(index) != room) places.Remove(defender.Assignment);
                }
            for (bool changed = true; changed;)
            {
                changed = false;
                var taken = living.Where(defender => !places.ContainsKey(defender.Assignment)).SelectMany(defender => defender.Mask.At(defender.Anchor)).ToHashSet();
                foreach (var defender in living)
                {
                    if (!places.TryGetValue(defender.Assignment, out var place)) continue;
                    var cells = defender.Mask.At(place).ToArray();
                    if (!cells.Any(taken.Contains)) { taken.UnionWith(cells); continue; }
                    places.Remove(defender.Assignment);
                    changed = true;
                    break;
                }
            }
        }

        // From now on the monsters of this room walk back from these places.
        private static void Keep(State state, Visit visit, string room, Dictionary<string, FineCell> places, FineOuterTime at)
        {
            DropImpossible(visit, room, state.Continuity, places);
            var corner = Corner(visit.Geometry, room);
            foreach (var defender in InRoom(visit, room))
            {
                state.Away.Remove(defender.Assignment);
                if (places.TryGetValue(defender.Assignment, out var place) && !place.Equals(defender.Anchor))
                    state.Away.Add(defender.Assignment, (new FineCell(place.X - corner.X, place.Y - corner.Y), at));
            }
        }

        // The party has left this floor. Its monsters stay where they are and walk back from there. A place counts only if the
        // monster is in the same room now as in the plan of the party (review 2, B4).
        private void LeaveMonsters(State state, Expedition party, FineOuterTime at)
        {
            var plan = party.Floor;
            var present = openFloors.SingleOrDefault(floor => floor.Floor == plan.Floor);
            if (present == null || !automaticMovement) return;
            string run = RunSimulationService.RunId(party.Sequence) + PostPrefix;
            var bodies = party.Motion.InspectCommitted().Where(body => !body.Adventurer).ToDictionary(body => body.Id, body => body.Anchor, StringComparer.Ordinal);
            foreach (string room in present.Defenders.Select(defender => defender.Station).Distinct(StringComparer.Ordinal).ToArray())
            {
                if (!plan.Geometry.HasRegion(room)) continue;
                FineCell from = Corner(plan.Geometry, room), to = Corner(present.Geometry, room);
                var places = InRoom(plan, room).Where(defender => bodies.ContainsKey(run + defender.Assignment)).ToDictionary(defender => defender.Assignment,
                    defender => bodies[run + defender.Assignment].Offset(to.X - from.X, to.Y - from.Y), StringComparer.Ordinal);
                Keep(state, present, room, places, at);
            }
        }

        // Where a party finds the monsters of a floor when it comes in. From then on the party's own record holds the places.
        private Dictionary<string, FineCell> MeetMonsters(State state, Visit plan, MonsterContinuityState condition, FineOuterTime at)
        {
            var result = new Dictionary<string, FineCell>(StringComparer.Ordinal);
            var present = openFloors.SingleOrDefault(floor => floor.Floor == plan.Floor);
            if (present == null) return result;
            foreach (string room in RoomsWithWalkers(state, present))
            {
                if (plan.Geometry.HasRegion(room))
                {
                    FineCell from = Corner(present.Geometry, room), to = Corner(plan.Geometry, room);
                    var now = Places(state, present, room, at);
                    var places = new Dictionary<string, FineCell>(StringComparer.Ordinal);
                    foreach (var defender in InRoom(plan, room))
                    {
                        // With another post in its plan, the party finds the monster at that post.
                        var here = InRoom(present, room).SingleOrDefault(item => item.Assignment == defender.Assignment);
                        if (here == null || !now.TryGetValue(defender.Assignment, out var place) ||
                            !here.Anchor.Offset(to.X - from.X, to.Y - from.Y).Equals(defender.Anchor)) continue;
                        places.Add(defender.Assignment, place.Offset(to.X - from.X, to.Y - from.Y));
                    }
                    DropImpossible(plan, room, condition, places);
                    foreach (var pair in places) result.Add(pair.Key, pair.Value);
                }
                foreach (var defender in InRoom(present, room)) state.Away.Remove(defender.Assignment);
            }
            return result;
        }

        // A change of who lives on an empty floor. The others have walked as they did until now, and go on from there. One that
        // comes back to life while somebody crosses its post appears at the nearest free place and walks the rest.
        private void Restand(State state, Visit visit, FineOuterTime at, Action change)
        {
            var before = RoomsWithWalkers(state, visit).ToDictionary(room => room, room => Places(state, visit, room, at), StringComparer.Ordinal);
            var dead = visit.Defenders.Where(defender => before.ContainsKey(defender.Station) && !Lives(state.Continuity, defender.Assignment)).ToArray();
            change();
            foreach (var room in before)
            {
                var risen = dead.Where(defender => defender.Station == room.Key && Lives(state.Continuity, defender.Assignment)).ToArray();
                if (risen.Length == 0 && InRoom(visit, room.Key).All(defender => dead.Contains(defender) || Lives(state.Continuity, defender.Assignment))) continue;
                Appear(visit, room.Key, room.Value, risen);
                Keep(state, visit, room.Key, room.Value, at);
            }
        }

        private static void Appear(Visit visit, string room, Dictionary<string, FineCell> places, IEnumerable<Defender> risen)
        {
            foreach (var defender in risen)
            {
                var grid = visit.Geometry.GridFor(defender.Mask);
                var blocked = new bool[grid.Count];
                foreach (var other in InRoom(visit, room))
                    if (places.TryGetValue(other.Assignment, out var place)) grid.Block(blocked, other.Mask.At(place));
                int post = grid.Index(defender.Anchor);
                var free = blocked[post] ? grid.Find(defender.Anchor, room, null, place => !blocked[place]) : null;
                places.Add(defender.Assignment, free.HasValue ? grid.At(free.Value.Place) : defender.Anchor);
            }
        }

        // The monsters on empty floors at this moment, for the picture: those that are not at their post.
        internal IReadOnlyDictionary<string, FineCell[]> ObserveMonstersOnTheirWay()
        {
            RequireIdle();
            var result = new Dictionary<string, FineCell[]>(StringComparer.Ordinal);
            var state = confirmed;
            foreach (var visit in openFloors)
            foreach (string room in RoomsWithWalkers(state, visit))
            {
                var places = Places(state, visit, room, state.Clock.ProcessedThrough);
                foreach (var defender in InRoom(visit, room))
                    if (places.TryGetValue(defender.Assignment, out var place) && !place.Equals(defender.Anchor))
                        result.Add(defender.Assignment, defender.Mask.At(place).ToArray());
            }
            return result;
        }

        // A save may hold only places that play can bring about: on an empty floor, one moment for each room, and nothing that
        // would have to be dropped.
        private void CheckAway(State state)
        {
            if (state.Away.Count == 0) return;
            int found = 0;
            for (int i = 0; i < openFloors.Length; i++)
            {
                var visit = openFloors[i];
                foreach (string room in RoomsWithWalkers(state, visit))
                {
                    var entries = InRoom(visit, room).Where(defender => state.Away.ContainsKey(defender.Assignment)).ToArray();
                    var at = state.Away[entries[0].Assignment].At;
                    var corner = Corner(visit.Geometry, room);
                    var places = entries.ToDictionary(defender => defender.Assignment,
                        defender => corner.Offset(state.Away[defender.Assignment].Place.X, state.Away[defender.Assignment].Place.Y), StringComparer.Ordinal);
                    int count = places.Count;
                    DropImpossible(visit, room, state.Continuity, places);
                    if (OccupiedAt(state, i) || places.Count != count || entries.Any(defender => !state.Away[defender.Assignment].At.Equals(at) ||
                        places[defender.Assignment].Equals(defender.Anchor))) throw new InvalidDataException(RootInvalid);
                    found += count;
                }
            }
            if (found != state.Away.Count) throw new InvalidDataException(RootInvalid);
        }
    }
}
