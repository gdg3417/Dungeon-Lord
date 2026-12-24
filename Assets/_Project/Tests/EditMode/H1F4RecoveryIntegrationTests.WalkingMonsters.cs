#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Monsters that walk (Monster-Movement-Design-2026-12-23.md, section 8).
    public partial class H1F4RecoveryIntegrationTests
    {
        static SortedDictionary<string, (FineCell Place, FineOuterTime At)> AwayOf(OccupiedRootBench bench) =>
            (SortedDictionary<string, (FineCell, FineOuterTime)>)StateOf(bench).GetType().GetField("Away", TimedAny).GetValue(StateOf(bench));

        static object[] FloorsOf(OccupiedRootBench bench) =>
            ((Array)typeof(FineDetachedForeground).GetField("openFloors", TimedAny).GetValue(bench.Dungeon.Core)).Cast<object>().ToArray();
        static FineFloorGeometry GeometryOf(object visit) => (FineFloorGeometry)visit.GetType().GetField("Geometry", TimedAny).GetValue(visit);

        // Play for less than a second and save nothing.
        static void Play(OccupiedRootBench bench, int milliseconds) =>
            bench.Dungeon.Advance(bench.Dungeon.PlayedThrough + milliseconds, bench.Validated);

        // Where every living monster stands, whoever is on its floor: in the party's record, on the way back, or at its post.
        // The key names the monster, the value the cells and the floor on which it stands.
        static Dictionary<string, (string Floor, FineCell[] Cells)> Stand(OccupiedRootBench bench)
        {
            var core = bench.Dungeon.Core;
            var result = new Dictionary<string, (string, FineCell[])>(StringComparer.Ordinal);
            var walking = core.ObserveMonstersOnTheirWay();
            var occupied = core.ObserveOccupiedFloors();
            var footprints = bench.Dungeon.Footprints;
            foreach (var record in core.NativeContinuity.Records.Where(record => record.Health > 0))
            {
                var post = bench.Dungeon.Placements.Single(item => item.AssignmentId == record.AssignmentId);
                if (post.InCustody) continue;
                if (occupied.TryGetValue(post.FloorInstanceId, out var view))
                {
                    var actor = view.Actors.FirstOrDefault(item => !item.Body.Adventurer && item.Body.Id.EndsWith("/" + record.AssignmentId, StringComparison.Ordinal));
                    if (actor.Body.Id != null) result.Add(record.AssignmentId, (post.FloorInstanceId, actor.Body.Mask.At(actor.Body.Anchor).ToArray()));
                    continue;
                }
                result.Add(record.AssignmentId, (post.FloorInstanceId, walking.TryGetValue(record.AssignmentId, out var cells) ? cells : footprints[record.AssignmentId].ToArray()));
            }
            return result;
        }

        static int Moved(FineCell[] from, FineCell[] to) => Math.Abs(from.Min(c => c.X) - to.Min(c => c.X)) + Math.Abs(from.Min(c => c.Y) - to.Min(c => c.Y));

        // Plays in steps of a tenth of a second. A monster takes a fifth for one foot, so in one step it moves by one foot at
        // most: through fights, deaths of whole parties, landings and new parties. It never leaves its room and never overlaps.
        sealed class Watch
        {
            readonly OccupiedRootBench bench;
            Dictionary<string, (string Floor, FineCell[] Cells)> before;
            internal readonly Dictionary<string, int> Steps = new Dictionary<string, int>(StringComparer.Ordinal);
            internal int Struck;
            int health;

            internal Watch(OccupiedRootBench bench) { this.bench = bench; before = Stand(bench); }
            internal void Forget() => before = Stand(bench);

            internal void Play(int milliseconds, Action<object> each = null)
            {
                for (int spent = 0; spent < milliseconds; spent += 100)
                {
                    H1F4RecoveryIntegrationTests.Play(bench, 100);
                    Look();
                    foreach (var party in LiveParties(bench.Dungeon.Core)) each?.Invoke(party);
                }
            }

            internal void Look()
            {
                var now = Stand(bench);
                var floors = FloorsOf(bench).ToDictionary(visit => (string)visit.GetType().GetField("Floor", TimedAny).GetValue(visit), GeometryOf, StringComparer.Ordinal);
                foreach (var floor in now.GroupBy(pair => pair.Value.Floor))
                {
                    var cells = floor.SelectMany(pair => pair.Value.Cells).ToArray();
                    Assert.That(cells.Distinct().Count(), Is.EqualTo(cells.Length), "Two monsters at one place.");
                }
                foreach (var pair in now)
                {
                    string room = bench.Dungeon.Placements.Single(item => item.AssignmentId == pair.Key).RoomInstanceId;
                    Assert.That(pair.Value.Cells.All(cell => floors[pair.Value.Floor].Region(cell) == "room:" + room), Is.True, pair.Key + " left its room.");
                    if (!before.TryGetValue(pair.Key, out var was) || was.Floor != pair.Value.Floor) continue;
                    int moved = Moved(was.Cells, pair.Value.Cells);
                    Assert.That(moved, Is.LessThanOrEqualTo(1), pair.Key + " jumped.");
                    if (moved > 0) Steps[pair.Key] = (Steps.TryGetValue(pair.Key, out int count) ? count : 0) + 1;
                }
                before = now;
                int left = LiveParties(bench.Dungeon.Core).Sum(party => MotionOf(party)?.InspectCommitted().Where(body => body.Adventurer).Sum(body => body.Health) ?? 0);
                if (left < health) Struck++;
                health = left;
            }
        }

        static OccupiedRootBench OneRoom(params FineRoomPurchase[] items)
        {
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench, 5000);
            Change(bench, BuyItems(bench, bench.First, items.Select(item => Purchase(FirstRoom(bench), item.CategoryId, item.OptionId,
                item.Location.X, item.Location.Y)).ToArray()));
            Spend(bench, 900);
            return bench;
        }

        // The next party that the test lets in, as soon as everybody has left. Visitors also come by themselves.
        static int NextParty(OccupiedRootBench bench, Action second)
        {
            for (int wait = 0; ; wait++)
            {
                Assert.That(wait, Is.LessThan(300));
                if (!LiveParties(bench.Dungeon.Core).Any())
                {
                    if (bench.Saves) bench.Save();
                    if (bench.Admit()) return RunOf(OnlyParty(bench));
                }
                second();
            }
        }

        static FineRoomPurchase Item(string category, string option, int x, int y) => Purchase(null, category, option, x, y);

        // The fault that the owner saw: monsters stood at the back of the room and died without a strike.
        [Test, Timeout(600000)]
        public void H1FineAMonsterAtTheBackWalksToThePartyAndStrikes([Values(MvpDungeonPlacementIds.GoblinOptionId, MvpDungeonPlacementIds.SkeletonOptionId)] string kind)
        {
            var bench = OneRoom(Item(MonsterCategory, kind, 9, 18), Item(LootCategory, Cache, 0, 16));
            string monster = At(bench, bench.First, 9, 18);
            var watch = new Watch(bench);
            int struck = 0, visits = 0, after = 0;
            for (; visits < 6; visits++)
            {
                int run = NextParty(bench, () => watch.Play(1000));
                watch.Forget();
                FineCell? ordered = null;
                for (int second = 0; Inside(bench, run); second++)
                {
                    Assert.That(second, Is.LessThan(300), Situation(Party(bench, run)));
                    int health = MonsterOf(bench, monster).Health;
                    watch.Play(1000, party => {
                        // After the order to retreat a monster walks no more, except to let somebody pass.
                        if (!PartyField<bool>(party, "RetreatRequired")) return;
                        var body = MotionOf(party).InspectCommitted().SingleOrDefault(item => item.Id == BodyOf(party, monster));
                        if (body.Id == null || body.Health <= 0) return;
                        if (ordered.HasValue && !ordered.Value.Equals(body.Anchor)) after++;
                        ordered = body.Anchor;
                    });
                }
                struck = watch.Struck;
                // Back at its post before the next party.
                for (int second = 0; second < 6 && !LiveParties(bench.Dungeon.Core).Any(); second++) watch.Play(1000);
                if (MonsterOf(bench, monster).Health > 0 && !LiveParties(bench.Dungeon.Core).Any()) Assert.That(bench.Dungeon.Core.ObserveMonstersOnTheirWay(), Is.Empty, "It is at its post again.");
            }
            TestContext.WriteLine($"WALK {kind}: visits={visits} strikes seen={struck} steps={watch.Steps.Values.Sum()} steps after the order to retreat={after}");
            Assert.That(watch.Steps.Values.Sum(), Is.GreaterThan(10)); Assert.That(struck, Is.GreaterThan(0));
        }

        // Many monsters, traps and loot on both floors, and always the next party at once. Nobody jumps, not even when a whole
        // party dies and the next one lands in the same moment, and no visit waits for monsters.
        [Test, Timeout(840000)]
        public void H1FineMonstersNeverJumpAndNeverLeaveTheirRoom()
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 5000);
            string first = FirstRoom(bench), second = bench.Second + ".room.player.0000";
            Change(bench, BuyItems(bench, bench.First, Purchase(first, MonsterCategory, Goblin, 9, 17), Purchase(first, MonsterCategory, Skeleton, 3, 12),
                    Purchase(first, TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId, 9, 8), Purchase(first, LootCategory, Cache, 14, 14)),
                BuyItems(bench, bench.Second, Purchase(second, MonsterCategory, Skeleton, 12, 17)));
            Spend(bench, 900);
            var trap = At(bench, bench.First, 9, 8);
            var watch = new Watch(bench);
            int landings = 0, late = 0, crossed = 0, met = 0;
            var landed = new HashSet<int>();
            for (int tenth = 0; tenth < 3000; tenth++)
            {
                if (bench.Admit()) { met += AwayOf(bench).Count; watch.Look(); }
                var due = LiveParties(bench.Dungeon.Core).Where(party => TimeInitialized(party, "TransferDue"))
                    .ToDictionary(RunOf, party => PartyField<FineOuterTime>(party, "TransferDue"));
                bool below = bench.Dungeon.Core.ObserveOccupiedFloors().ContainsKey(bench.Second);
                watch.Play(100);
                foreach (var party in LiveParties(bench.Dungeon.Core).Where(party => TimeInitialized(party, "LandedAt")))
                {
                    if (!landed.Add(RunOf(party))) continue;
                    landings++;
                    // With nobody on the next floor the party arrives on time, wherever the monsters behind it are.
                    if (!below && due.TryGetValue(RunOf(party), out var time) && !time.Equals(PartyField<FineOuterTime>(party, "LandedAt"))) late++;
                }
                foreach (var spot in Stand(bench).Values.Where(item => item.Floor == bench.First))
                    if (spot.Cells.Intersect(bench.Dungeon.Footprints[trap]).Any()) crossed++;
                if (tenth % 170 == 0) bench.Save();
            }
            TestContext.WriteLine($"MANY visits={bench.Admissions} landings={landings} late={late} on the trap={crossed} strikes={watch.Struck} steps={string.Join(",", watch.Steps.Values)}");
            Assert.That(landings, Is.GreaterThan(2)); Assert.That(late, Is.Zero);
            Assert.That(watch.Steps.Count, Is.GreaterThan(3)); Assert.That(crossed, Is.GreaterThan(0), "A monster crosses a trap, and nothing happens to it.");
        }

        // Saved and opened again at any moment, a dungeon goes on exactly as one that was never saved: in the middle of a step,
        // of a fight, and of the way back.
        [Test, Timeout(840000)]
        public void H1FineWalkingMonstersSurviveASaveAtAnyMoment([Values(1700, 5000, 9900)] int milliseconds)
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 5000);
            string first = FirstRoom(bench), second = bench.Second + ".room.player.0000";
            Change(bench, BuyItems(bench, bench.First, Purchase(first, MonsterCategory, Goblin, 9, 17), Purchase(first, MonsterCategory, Skeleton, 3, 12), Purchase(first, LootCategory, Cache, 14, 14)),
                BuyItems(bench, bench.Second, Purchase(second, MonsterCategory, Skeleton, 12, 17)));
            Spend(bench, 900);
            var twin = bench.Twin();
            twin.Saves = false;
            int middle = 0, back = 0, inside = 0;
            for (int time = 0; time < 200000; time += milliseconds)
            {
                Assert.That(twin.Admit(), Is.EqualTo(bench.Admit()));
                Play(bench, milliseconds); Play(twin, milliseconds);
                if (bench.Dungeon.Core.ObserveMonstersOnTheirWay().Count > 0) back++;
                foreach (var party in LiveParties(bench.Dungeon.Core))
                {
                    inside++;
                    if (MotionOf(party).InspectCommitted().Any(body => !body.Adventurer && MotionOf(party).InFlight(body.Id))) middle++;
                }
                bench.Save();
                bench.AssertSameExecution(twin);
            }
            TestContext.WriteLine($"SAVED every {milliseconds} ms: inside={inside} in the middle of a step={middle} on the way back={back} visits={bench.Admissions}");
            Assert.That(inside, Is.GreaterThan(5)); Assert.That(middle + back, Is.GreaterThan(0));
        }

        // Puts monsters of an empty floor somewhere in their room, as if a party had just left.
        static void Leave(OccupiedRootBench bench, params (string Monster, int X, int Y)[] places)
        {
            var at = bench.Dungeon.Core.ProcessedThrough;
            foreach (var place in places) AwayOf(bench)[place.Monster] = (new FineCell(place.X, place.Y), at);
            bench.Save();
        }

        // The same for the way back on an empty floor: opened from the disk at any moment of it, the dungeon goes on the same way.
        [Test, Timeout(300000)]
        public void H1FineAWayBackGoesOnAfterASaveAtAnyMoment()
        {
            var bench = OneRoom(Item(MonsterCategory, Goblin, 2, 16), Item(MonsterCategory, Skeleton, 16, 16));
            StateOf(bench).GetType().GetField("NextOpportunity", TimedAny).SetValue(StateOf(bench), null); // No visitors meanwhile.
            Leave(bench, (At(bench, bench.First, 2, 16), 2, 2), (At(bench, bench.First, 16, 16), 14, 2));
            int saved = 0;
            for (; bench.Dungeon.Core.ObserveMonstersOnTheirWay().Count > 0; saved++)
            {
                Assert.That(saved, Is.LessThan(40));
                var opened = bench.Twin();
                Assert.That(opened.Dungeon.Core.ObserveMonstersOnTheirWay().Keys, Is.EqualTo(bench.Dungeon.Core.ObserveMonstersOnTheirWay().Keys));
                Play(bench, 700); Play(opened, 700);
                opened.AssertSameExecution(bench);
                bench.Save();
            }
            TestContext.WriteLine($"BACK opened {saved} times on the way back");
            Assert.That(saved, Is.GreaterThan(3));
        }

        static bool AtPost(OccupiedRootBench bench, string monster) => !bench.Dungeon.Core.ObserveMonstersOnTheirWay().ContainsKey(monster);
        static FineCell Lowest(IEnumerable<FineCell> cells) => new FineCell(cells.Min(cell => cell.X), cells.Min(cell => cell.Y));

        // Two monsters that stand on each other's posts help each other, and nobody searches for ever (review 2, B5 and B6).
        [Test, Timeout(300000)]
        public void H1FineMonstersThatBlockEachOtherFindTheirPosts()
        {
            var bench = OneRoom(Item(MonsterCategory, Goblin, 4, 14), Item(MonsterCategory, Skeleton, 14, 14)); // Two are the most that this room holds.
            string a = At(bench, bench.First, 4, 14), b = At(bench, bench.First, 14, 14);
            Leave(bench, (a, 14, 14), (b, 4, 14));
            Assert.That(AtPost(bench, a) || AtPost(bench, b), Is.False);
            var watch = new Watch(bench);
            int seconds = 0;
            for (; bench.Dungeon.Core.ObserveMonstersOnTheirWay().Count > 0; seconds++) { Assert.That(seconds, Is.LessThan(90)); watch.Play(1000); }
            TestContext.WriteLine($"HOME after {seconds} s, steps {string.Join(",", watch.Steps.Values)}");
            Assert.That(new[] { a, b }.All(monster => AtPost(bench, monster)), Is.True);
        }

        // Its post is closed off by loot nodes. The monster goes nowhere, does not jump, and the next party finds it there.
        [Test, Timeout(300000)]
        public void H1FineAMonsterThatCannotGoHomeStays()
        {
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench, 5000);
            PlaceUnchecked(bench,
                Purchase(FirstRoom(bench), MonsterCategory, Goblin, 18, 18),
                Purchase(FirstRoom(bench), LootCategory, MvpDungeonPlacementIds.BasicLootNodeOptionId, 16, 18),
                Purchase(FirstRoom(bench), LootCategory, MvpDungeonPlacementIds.BasicLootNodeOptionId, 18, 16));
            bench.Save();
            Spend(bench, 900);
            string monster = bench.Dungeon.Placements.Single(item => bench.Dungeon.Core.NativeContinuity.Records.Any(record => record.AssignmentId == item.AssignmentId)).AssignmentId;
            StateOf(bench).GetType().GetField("NextOpportunity", TimedAny).SetValue(StateOf(bench), null); // No visitors meanwhile.
            Leave(bench, (monster, 12, 12));
            var cells = Stand(bench)[monster].Cells;
            var watch = new Watch(bench);
            var time = Stopwatch.StartNew();
            for (int minute = 0; minute < 5; minute++) watch.Play(60000);
            Assert.That(Stand(bench)[monster].Cells, Is.EqualTo(cells)); Assert.That(watch.Steps, Is.Empty);
            Assert.That(bench.Admit(), Is.True);
            watch.Look();
            Assert.That(AwayOf(bench), Is.Empty, "The party's own record holds the place now.");
            Empty(bench);
            TestContext.WriteLine($"STAYS {time.ElapsedMilliseconds} ms for all of it");
        }

        // What the player does while monsters walk back (review 2, B4).
        [Test, Timeout(600000)]
        public void H1FineBuildingWhileMonstersWalkBack([Values("post moved", "other post moved", "stored", "retired", "loot on its place", "upgraded", "other floor")] string what)
        {
            var bench = what == "other floor" ? OccupiedRootBench.Build() : OccupiedRootBench.Build(single: true);
            Spend(bench, 5000);
            string room = FirstRoom(bench);
            Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Goblin, 2, 16), Purchase(room, MonsterCategory, Goblin, 16, 16)));
            Spend(bench, 900);
            string one = At(bench, bench.First, 2, 16), other = At(bench, bench.First, 16, 16);
            Leave(bench, (one, 2, 2), (other, 16, 2));
            var watch = new Watch(bench);
            watch.Play(1000);
            var before = Stand(bench);
            Assert.That(Lowest(before[one].Cells).Y, Is.EqualTo(Lowest(bench.Dungeon.Footprints[one]).Y - 9), "Five feet of fourteen.");
            if (what == "post moved") Change(bench, Shift(bench, bench.First, one, 8, 16));
            else if (what == "other post moved") Change(bench, Shift(bench, bench.First, other, 10, 16));
            else if (what == "stored") Change(bench, Store(bench, bench.First, one));
            else if (what == "retired") Change(bench, GiveUp(bench, bench.First, one, Goblin, 1));
            else if (what == "loot on its place") Change(bench, BuyItems(bench, bench.First, Purchase(room, LootCategory, Cache, 1, 6)));
            else if (what == "upgraded") Change(bench, Raise(bench, bench.First, one, Goblin, 1, 2));
            else Change(bench, Bring(bench, bench.First, bench.Second, one, bench.Second + ".room.player.0000", 12, 12));
            var after = Stand(bench);
            if (what == "stored" || what == "retired") Assert.That(after.ContainsKey(one), Is.False);
            else if (what == "loot on its place" || what == "other floor") Assert.That(AtPost(bench, one), Is.True, "Its place is gone.");
            // A new post does not move the monster. It walks there.
            else Assert.That(after[one].Cells, Is.EqualTo(before[one].Cells));
            Assert.That(after[other].Cells, Is.EqualTo(before[other].Cells), "The other one goes on.");
            watch.Forget();
            for (int second = 0; bench.Dungeon.Core.ObserveMonstersOnTheirWay().Count > 0; second++) { Assert.That(second, Is.LessThan(30)); watch.Play(1000); }
            bench.Save();
        }

        // Two parties that both have the same monster in their plans, on different floors: the first one still fights it below
        // when the player brings it up, and the next party meets it there. Both charge the one real monster, and only its real
        // floor remembers where it was (review 1, C2 and C10; review 2, B4).
        [Test, Timeout(600000)]
        public void H1FineOneMonsterInThePlansOfTwoParties()
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 5000);
            string first = FirstRoom(bench), second = bench.Second + ".room.player.0000";
            var terms = bench.Inputs.Monsters.Progression;
            var buy = Roster(bench, bench.Second);
            buy.Purchases = new[] { Purchase(second, MonsterCategory, Skeleton, 9, 16) };
            buy.PurchaseLevels = new[] { terms.MaximumLevel };
            Change(bench, buy);
            Change(bench, BuyItems(bench, bench.First, Purchase(first, LootCategory, Cache, 14, 14)));
            Spend(bench, 900);
            string monster = At(bench, bench.Second, 9, 16);
            int full = MonsterOf(bench, monster).Health;
            Assert.That(bench.Admit(), Is.True);
            int one = RunOf(OnlyParty(bench));
            for (int wait = 0; !Inside(bench, one) || PartyField<int>(Party(bench, one), "FloorOrdinal") == 0; wait++) { Assert.That(wait, Is.LessThan(300)); bench.Observe(); }
            Change(bench, Bring(bench, bench.Second, bench.First, monster, first, 9, 12));
            Assert.That(bench.Admit(), Is.True, "The first floor is empty.");
            int two = LiveParties(bench.Dungeon.Core).Select(RunOf).Max(), both = 0;
            for (int wait = 0; Inside(bench, one) || Inside(bench, two); wait++)
            {
                Assert.That(wait, Is.LessThan(400));
                bool pair = Inside(bench, one) && Inside(bench, two);
                bench.Observe();
                if (pair && Inside(bench, one) && Inside(bench, two)) both++;
                var record = MonsterOf(bench, monster);
                Assert.That(record.Health == 0, Is.EqualTo(record.RevivalRequired));
                foreach (int run in new[] { one, two })
                    if (Inside(bench, run) && !record.RevivalRequired && PartyField<int>(Party(bench, run), "FloorOrdinal") == (run == one ? 1 : 0))
                        Assert.That(record.Health, Is.LessThanOrEqualTo(Math.Max(CopyHealth(Party(bench, run), monster), full)));
                foreach (string away in AwayOf(bench).Keys)
                    Assert.That(bench.Dungeon.Placements.Single(item => item.AssignmentId == away).FloorInstanceId, Is.EqualTo(away == monster ? bench.First : bench.Second));
            }
            TestContext.WriteLine($"TWO both inside for {both} s, monster {MonsterOf(bench, monster).Health} of {full}");
            Assert.That(both, Is.GreaterThan(0));
        }

        // Two monsters directly behind the door, and adventurers who have to come in. Nobody is stuck, wherever they start (B1).
        [Test, Timeout(840000)]
        public void H1FineMonstersNearTheDoorLetTheFightHappen()
        {
            int seen = 0, struck = 0, longest = 0;
            foreach (var (x, y, u, v) in new[] { (8, 0, 11, 0), (9, 1, 12, 1), (6, 0, 9, 3), (4, 0, 14, 0), (7, 2, 10, 2), (9, 0, 9, 3) })
            {
                var bench = OneRoom(Item(MonsterCategory, Goblin, x, y), Item(MonsterCategory, Skeleton, u, v), Item(LootCategory, Cache, 15, 15));
                bench.Saves = false;
                var watch = new Watch(bench);
                for (int visit = 0; visit < 3; visit++)
                {
                    int run = NextParty(bench, () => watch.Play(1000)), tenths = 0;
                    watch.Forget();
                    for (; Inside(bench, run); tenths++) { Assert.That(tenths, Is.LessThan(2400), $"{x},{y} {u},{v}: " + Situation(Party(bench, run))); watch.Play(100); }
                    longest = Math.Max(longest, tenths / 10); seen++;
                }
                struck += watch.Struck;
            }
            TestContext.WriteLine($"DOOR visits={seen} strikes={struck} longest={longest} s");
            Assert.That(struck, Is.GreaterThan(0));
        }

        // Somebody strikes it from further away than it notices. During the fight it walks to them all the same (B2). A loot node
        // on the way hides the target now and then, and the monster does not walk to and fro.
        [Test, Timeout(600000)]
        public void H1FineAMonsterThatIsStruckFromFarAwayComes([Values] bool behindLoot)
        {
            var bench = behindLoot ? OneRoom(Item(MonsterCategory, Goblin, 9, 17), Item(LootCategory, Cache, 9, 11), Item(LootCategory, Cache, 14, 14))
                : OneRoom(Item(MonsterCategory, Goblin, 9, 17), Item(LootCategory, Cache, 0, 15));
            bench.Saves = false;
            string monster = At(bench, bench.First, 9, 17);
            if (!behindLoot)
            {
                var notice = (Dictionary<string, FineAttackProfile>)typeof(FineDetachedForeground).GetField("notice", TimedAny).GetValue(bench.Dungeon.Core);
                foreach (string kind in notice.Keys.ToArray()) notice[kind] = new FineAttackProfile(FineDeliveryKind.Manifested, 8, 1, 1);
            }
            int steps = 0, turns = 0, visits = 0;
            for (; visits < 5; visits++)
            {
                int run = NextParty(bench, () => Play(bench, 1000));
                FineCell? last = null, way = null;
                for (int tenth = 0; Inside(bench, run); tenth++)
                {
                    Assert.That(tenth, Is.LessThan(2400));
                    Play(bench, 100);
                    if (!Inside(bench, run)) break;
                    var body = MotionOf(Party(bench, run)).InspectCommitted().SingleOrDefault(item => item.Id == BodyOf(Party(bench, run), monster));
                    if (body.Id == null || body.Health <= 0) break;
                    if (last.HasValue && !last.Value.Equals(body.Anchor))
                    {
                        var step = new FineCell(body.Anchor.X - last.Value.X, body.Anchor.Y - last.Value.Y);
                        steps++;
                        if (way.HasValue && way.Value.X == -step.X && way.Value.Y == -step.Y) turns++;
                        way = step;
                    }
                    last = body.Anchor;
                }
                for (int second = 0; Inside(bench, run); second++) { Assert.That(second, Is.LessThan(300)); Play(bench, 1000); }
            }
            TestContext.WriteLine($"FAR behindLoot={behindLoot} visits={visits} steps={steps} turned round={turns}");
            Assert.That(steps, Is.GreaterThan(5)); Assert.That(turns * 5, Is.LessThanOrEqualTo(steps));
        }

        // Loot that the party has seen and can reach is taken before it leaves, wherever the exit is (L3), and a trap in a corner
        // that nobody steps on does not spoil the success (L4).
        [Test, Timeout(600000)]
        public void H1FineLootOnTheWayIsTakenAndAnUntouchedTrapDoesNotMatter()
        {
            var bench = OneRoom(Item(LootCategory, Cache, 0, 2), Item(LootCategory, Cache, 16, 9),
                Item(TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId, 18, 18), Item(MonsterCategory, Goblin, 9, 14));
            string trap = At(bench, bench.First, 18, 18);
            string[] loot = bench.Dungeon.Placements.Where(item => item.AssignmentId.Contains(".loot")).Select(item => item.AssignmentId).ToArray();
            Assert.That(loot.Length, Is.EqualTo(2)); // The most that this room holds.
            bench.Saves = false;
            int wins = 0, taken = 0, left = 0, unseen = 0, untouched = 0;
            for (int visit = 0; visit < 8; visit++)
            {
                int run = NextParty(bench, () => Play(bench, 1000));
                var known = new HashSet<FineCell>();
                HashSet<string> attempted = new HashSet<string>(StringComparer.Ordinal), reached = new HashSet<string>(StringComparer.Ordinal);
                bool back = false;
                for (int second = 0; Inside(bench, run); second++)
                {
                    Assert.That(second, Is.LessThan(300), Situation(Party(bench, run)));
                    var party = Party(bench, run);
                    known.UnionWith(PartyField<HashSet<FineCell>>(party, "Known"));
                    foreach (var (_, note) in PrivateNotes(party)) known.UnionWith(PartyField<HashSet<FineCell>>(note, "Cells"));
                    back |= PartyField<bool>(party, "RetreatRequired");
                    Play(bench, 200);
                    // A party that has left forgets this, so it is collected on the way.
                    attempted.UnionWith(PartyField<HashSet<string>>(Party(bench, run), "Attempted"));
                    reached.UnionWith(PartyField<HashSet<string>>(Party(bench, run), "ReachedAssignments"));
                }
                var outcome = OccupiedRootBench.RuntimeOf(bench.Dungeon.Core).runHistory.LatestOutcome;
                if (!back && outcome.RoomResolutions[0].SurvivorsLeaving > 0)
                {
                    wins++;
                    Assert.That(outcome.ClearedRoomCount, Is.EqualTo(1), "The Goblin is down.");
                    if (!reached.Contains(trap)) untouched++;
                    taken += loot.Count(attempted.Contains);
                    foreach (string node in loot.Except(attempted))
                        if (bench.Dungeon.Footprints[node].Any(known.Contains)) left++; else unseen++;
                }
                Play(bench, 40000);
            }
            TestContext.WriteLine($"LOOT wins={wins} taken={taken} seen and left={left} never seen={unseen} visits past the trap={untouched}");
            Assert.That(wins, Is.GreaterThan(0)); Assert.That(left, Is.Zero); Assert.That(taken, Is.GreaterThan(0)); Assert.That(untouched, Is.GreaterThan(0));
        }

        // The goal of the design: a second of play in a full large room costs at most 100 ms of calculation (review 2, B8).
        [Test, Timeout(840000)]
        public void H1FineAFullLargeRoomIsCalculatedFastEnough()
        {
            var bench = OccupiedRootBench.Build(adverse: true);
            Spend(bench, 5000);
            string first = FirstRoom(bench), large = bench.Second + ".room.player.0000";
            Change(bench, BuyItems(bench, bench.First, Purchase(first, LootCategory, Cache, 15, 15)));
            int monsters = 0;
            string reason = null;
            foreach (var (category, option, spots) in new[] {
                (MonsterCategory, Goblin, new[] { (4, 26), (12, 26), (20, 26), (12, 20) }),
                (LootCategory, Cache, new[] { (4, 18), (20, 18), (6, 10), (16, 10) }),
                (TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId, new[] { (12, 5), (9, 14), (16, 14), (12, 10) }) })
                foreach (var (x, y) in spots)
                {
                    var buy = BuyItems(bench, bench.Second, Purchase(large, category, category == MonsterCategory && monsters % 2 == 1 ? Skeleton : option, x, y));
                    string refused = Refused(bench, buy);
                    if (refused != null) { reason = category + ": " + refused; continue; }
                    Change(bench, buy);
                    if (category == MonsterCategory) monsters++;
                }
            Spend(bench, 900);
            bench.Saves = false;
            Assert.That(bench.Admit(), Is.True);
            int run = RunOf(OnlyParty(bench));
            var seconds = new List<double>();
            var room = GeometryOf(FloorsOf(bench)[1]);
            int width = Enumerable.Range(room.Lowest.X, room.Highest.X - room.Lowest.X + 1).Count(x =>
                Enumerable.Range(room.Lowest.Y, room.Highest.Y - room.Lowest.Y + 1).Any(y => room.Region(new FineCell(x, y)) == "room:" + large));
            for (int wait = 0; Inside(bench, run); wait++)
            {
                Assert.That(wait, Is.LessThan(900), Situation(Party(bench, run)));
                bool below = PartyField<int>(Party(bench, run), "FloorOrdinal") == 1;
                var time = Stopwatch.StartNew();
                Play(bench, 1000);
                if (below) seconds.Add(time.Elapsed.TotalMilliseconds);
            }
            seconds.Sort();
            TestContext.WriteLine($"FULL room {width} feet wide, {monsters} monsters ({reason}); seconds={seconds.Count} average={seconds.Average():F1} ms median={seconds[seconds.Count / 2]:F1} worst={seconds.Last():F1}");
            Assert.That(monsters, Is.GreaterThan(1)); Assert.That(seconds.Count, Is.GreaterThan(5));
            Assert.That(seconds.Average(), Is.LessThan(100));
        }
    }
}
#endif
