#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;
using Fixture = DungeonBuilder.M0.Tests.EditMode.DetachedCanonicalWriteAuthorityTests.Fixture;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Owner decision 2026-12-21. The native root's limits must admit every state the game accepts, stored items
    // included. They were once sized without stored items, and a save could then be played but no longer compacted.
    // This test holds every input of the derivation. When one changes, the limits must be derived again before the
    // new inputs are pinned. Milestone 4 raises the spatial record cap for five floors and must come through here.
    public class FineRootLimitDerivationTests
    {
        const string Changed = "fine.test.limit_derivation: the spatial record cap or the content rules changed. Derive fine_store_limits.json " +
            "again (docs/planning/native-root-format/List-Counts-And-Stored-Items-2026-12-21.md, section 6), then pin the new inputs.";

        const string Inputs =
            "records=165 tiles=64 floors=2 parties=2 partySize=5 history=10 lootRolls=2\n" +
            "floor=0 space=60 bounds=12x12 branches=1\n" +
            "floor=1 space=80 bounds=14x14 branches=1\n" +
            "room=spatial.room.basic size=4x4 connections=3 content=2/2/2\n" +
            "room=spatial.room.large_chamber size=5x6 connections=3 content=4/4/4\n" +
            "room=spatial.room.rectangle size=3x5 connections=3 content=3/1/2\n" +
            "corridor=spatial.corridor.straight_stone length=1-6 width=1 content=0/1/1 slotTiles=2 slots=1 tiers=2\n" +
            "fixed=spatial.fixed.completion_terminal size=2x2\n" +
            "fixed=spatial.fixed.entrance_hall size=3x2\n" +
            "monsterLevel=20 classes=goblin:10,skeleton:7,zombie:3 longestOption=43 longestCategory=28 stored=ReturnToPlayerCustody:9\n" +
            "nativeCommands=FineReposition,FineStarter,FineRoomContent,FineFloorLayout,FineBuilding\n";

        // Measured on the fullest native saves, storage and visit results excluded.
        // An empty floor with three rooms and full 80 tiles measured 5,540 bytes of structure. Since step 9 players build floors
        // themselves: H1FineTheFullestFloorFitsWhatTheLimitsCount looks for the largest floor and checks it against this number.
        internal const int PrimaryFixedBytes = 8 * 1024, PrimaryFloorStructureBytes = 8 * 1024;
        // Measured on 2026-12-25 by H1FineTheLargestVisitResultFitsItsRecord, with both floors as full as a player can make them (3 and 4
        // rooms, 40 things). That test fails when one of them becomes too small. The runtime of the whole dungeon had 1,743 bytes, one
        // floor of it 7,565 with 24 things, so 36 things need less than this. The finished researches of the monster classes and forms come
        // on top of the 1,743 bytes: at most 2,048 more for all steps of the milestone.
        internal const int RuntimeFixedBytes = 4 * 1024, RuntimeFloorBytes = 12 * 1024;
        // The save document of that dungeon without its visit results: 41,717 bytes.
        internal const int DocumentThings = 40, DocumentBytes = 44 * 1024, DocumentNodes = 4096, DocumentRecords = 1024;
        // What a floor needs under the record cap: itself, its lifecycle, two fixed structures, two nodes and one edge, and for each
        // room the room, its semantics, a node and an edge. The smallest dungeon that can hold content has one floor with one room. Everything else under the record cap can be stored items.
        // The limits are set once for the whole milestone (design of step 2, 3.3): a monster at level 20, which is step 3, with eight
        // paid classes and forms, which is step 4. The longest name of the fight data stands for each of them.
        internal const int FinalLevel = 20, FinalProfiles = 8;
        const int FloorStructure = 7, RoomStructure = 4, SmallestStructure = FloorStructure + RoomStructure;
        // MEASURED, not calculated, and therefore counted twice below. One party inside, in 773 parties of long automatic play
        // (Code-Review-Fixes-2026-12-22.md, section 3): the largest movement part, and the largest rest of a record (roster,
        // fight, way back, rooms, loot, rewards). Both were measured in the older format, with trap notes and with full copies
        // of each sighting. A finished party keeps only a short report. Measured again on 2026-12-25 with both floors full: 2,618 bytes of
        // movement, 9,415 for the rest and 1,490 for a finished party. The older, larger numbers stay, because they come from more play.
        internal const int ExpeditionMotionBytes = 20 * 1024, ExpeditionOtherBytes = 19 * 1024, FinishedPartyBytes = 16 * 1024;

        [Test]
        public void TheNativeLimitsAdmitEveryStateUpToTheRecordCap()
        {
            var catalog = Fixture.Create(null).Production.Catalog;
            var save = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile;
            int Number(string path, string name) => Regex.Matches(File.ReadAllText("Assets/_Project/" + path), "\"" + name + "\"\\s*:\\s*([0-9]+)")
                .Cast<Match>().Max(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
            var policy = JsonPolicies();
            string[] options = policy.Select(p => p.Option).ToArray();
            var text = new StringBuilder();
            int cap = save.Canonical.Spatial.MaximumRecords, history = Number("Data/Bootstrap/run_simulation_config.json", "MaxRunHistoryEntries");
            text.Append($"records={cap} tiles={save.Canonical.Spatial.MaximumMaterializedTiles} floors={FineDetachedForeground.NativeFloorCapacity} " +
                $"parties={Number("Resources/living_dungeon_foreground_v2.json", "GameplayPartyCapacity")} " +
                $"partySize={Number("Data/Bootstrap/run_simulation_config.json", "MaxPartySize")} history={history} " +
                $"lootRolls={Number("Data/Bootstrap/loot_config.json", "maxRollCount")}\n");
            foreach (var f in catalog.Floors.OrderBy(f => f.FloorIndex)) text.Append($"floor={f.FloorIndex} space={f.FinalFloorSpaceCapacity} bounds={f.Bounds.Width}x{f.Bounds.Height} branches={f.OptionalBranchAllowance}\n");
            foreach (var r in catalog.Rooms.OrderBy(r => r.RoomDefinitionId, StringComparer.Ordinal))
                text.Append($"room={r.RoomDefinitionId} size={r.GrossFootprint.Width}x{r.GrossFootprint.Height} connections={r.MaximumConnectionCount} content={r.MonsterCapacity}/{r.TrapCapacity}/{r.LootCapacity}\n");
            foreach (var c in catalog.Corridors.OrderBy(c => c.CorridorDefinitionId, StringComparer.Ordinal))
                text.Append($"corridor={c.CorridorDefinitionId} length={c.MinimumLength}-{c.MaximumLength} width={c.Width} content={c.MonsterCapacity}/{c.TrapCapacity}/{c.LootCapacity} " +
                    $"slotTiles={Number("Resources/research_projects.json", "tilesPerPotentialTrapSlot")} slots={Number("Resources/research_projects.json", "initialTrapSlots")} " +
                    $"tiers={Number("Resources/research_projects.json", "corridorTrapCapacityTier")}\n");
            foreach (var s in catalog.FixedStructures.OrderBy(s => s.StructureDefinitionId, StringComparer.Ordinal))
                text.Append($"fixed={s.StructureDefinitionId} size={s.GrossFootprint.Width}x{s.GrossFootprint.Height}\n");
            string longestCategory = policy.Select(p => p.Category).OrderByDescending(c => c.Length).First();
            var progression = MonsterProgressionRules.Load();
            string classes = string.Join(",", progression.Combat.EnabledMonsterIds.Where(progression.IsKind).OrderBy(id => id.Split('.').Last(), StringComparer.Ordinal)
                .Select(id => id.Split('.').Last() + ":" + progression.ClassesOf(id).Count()));
            text.Append($"monsterLevel={Number("Resources/monster_progression.json", "MaximumLevel")} classes={classes} longestOption={options.Max(o => o.Length)} longestCategory={longestCategory.Length} " +
                "stored=" + string.Join(",", policy.GroupBy(p => (StructuralContentRemovalPolicy)p.Policy).Select(g => $"{g.Key}:{g.Count()}")) + "\n");
            text.Append("nativeCommands=" + string.Join(",", Enum.GetValues(typeof(DungeonDraftCommandKind)).Cast<DungeonDraftCommandKind>()
                .Where(k => k.ToString().StartsWith("Fine", StringComparison.Ordinal)).OrderBy(k => (int)k)) + "\n");
            Assert.That(text.ToString(), Is.EqualTo(Inputs), Changed);

            // The derivation: the largest entries the production writers produce, for as many items as the cap allows.
            var limits = FineRootTestLimits.Production.Store;
            int items = cap - SmallestStructure;
            Assert.That(items, Is.LessThanOrEqualTo(limits.ListEntries), Changed);
            const string floor = "canonical.floor.01";
            string room = floor + ".room.player.0000", edge = floor + ".edge.native.00000000";
            string Longest(string category) => policy.Where(p => p.Category == category).Select(p => p.Option).OrderByDescending(o => o.Length).First();
            int Returned(string id, string category) => UnityEngine.JsonUtility.ToJson(new ReturnedStructuralContent { AssignmentId = id, CategoryId = category,
                OptionId = Longest(category), Sequence = 9999, RemovalDisposition = StructuralContentRemovalDisposition.ReturnToPlayerCustody }).Length + 1;
            var serial = save.Canonical.Serialized;
            int Text(Action<ContractJsonWriter> write) { var writer = new ContractJsonWriter(serial); write(writer); return writer.Finish().Length; }
            const string monsters = MvpDungeonPlacementIds.MonsterCategoryId, traps = MvpDungeonPlacementIds.TrapCategoryId, loot = MvpDungeonPlacementIds.LootNodeCategoryId;
            Assert.That(progression.MaximumLevel, Is.LessThanOrEqualTo(FinalLevel), Changed);
            // One monster can pay for the classes without a form, and then for one way through the forms with their classes.
            int Payable(string kind)
            {
                var all = progression.ClassesOf(kind).ToArray();
                return all.Count(id => progression.FormOf(id) == null) + all.Where(progression.IsForm).Select(form => all.Count(id =>
                    progression.FormOf(id) is string own && progression.Way(form).Contains(own))).DefaultIfEmpty(0).Max();
            }
            Assert.That(progression.Combat.EnabledMonsterIds.Where(progression.IsKind).Max(Payable), Is.LessThanOrEqualTo(FinalProfiles), Changed);
            MonsterContinuityState Monsters(int count) => new MonsterContinuityState(Enumerable.Range(0, count).Select(i =>
                LargestMonster(room + ".content.monster." + i.ToString("0000", System.Globalization.CultureInfo.InvariantCulture))).ToArray(), true, true, LargestAchievements());
            int One(Func<int, MonsterContinuityState> of) => Text(w => MonsterContinuity.Write(w, of(2))) - Text(w => MonsterContinuity.Write(w, of(1)));
            int monster = One(Monsters), met = One(count => Monsters(count).ForParty());
            // What stands around the monsters: the achievements of the dungeon.
            int memory = Text(w => MonsterContinuity.Write(w, Monsters(1))) - monster;
            int trap = Text(w => TrapApparatusState.InitializeUnproven(new[] { edge + ".content.trap.0000", edge + ".content.trap.0001" }).Write(w)) -
                Text(w => TrapApparatusState.InitializeUnproven(new[] { edge + ".content.trap.0000" }).Write(w)) + 4;
            int placement = Text(w => FineNativeRoomContent.Write(w, new[] { new FineNativeRoomContent.Placement(edge + ".content.trap.0000", floor,
                new FineDraftLocation { EdgeId = edge, EdgeLineage = new string('a', 64), Segment = 5, X = 4, Y = 4, QuarterTurns = 3 }, 25).ReturnToCustody() }));
            int stored = new[] { Returned(room + ".content.monster.0000", monsters) + monster, Returned(edge + ".content.trap.0000", traps) + trap,
                Returned(room + ".content.loot.0000", loot) }.Max();
            int assignment = UnityEngine.JsonUtility.ToJson(new RoomContentAssignment { AssignmentId = room + ".content.monster.0000", RoomInstanceId = room,
                CategoryId = longestCategory, OptionId = options.OrderByDescending(o => o.Length).First(), Sequence = 9999, RoomLocalPosition = new TileCoordinate(9, 9) }).Length + 1;
            int codec = new[] { (room + ".content.monster.0000", monsters), (edge + ".content.trap.0000", traps), (room + ".content.loot.0000", loot) }
                .Max(e => 1 + 3 * 5 + e.Item1.Length + e.Item2.Length + Longest(e.Item2).Length + 8 + 4);

            int ActiveOnOneFloor = FineLargestVisit.Production.Things.Max();

            // A party of five in the dungeon. What it has seen is stored as areas, and the size of an area depends on the floor
            // and not on what was seen: at most seen cells, corpses and two sets of openings for the party and for each member,
            // and for each member the places where it stood. Of each monster on the floor the party knows one sighting, and
            // each member at most one newer one. The party also keeps the condition of every monster and the place of every
            // item from the moment it came in.
            int parties = Number("Resources/living_dungeon_foreground_v2.json", "GameplayPartyCapacity"), members = Number("Data/Bootstrap/run_simulation_config.json", "MaxPartySize");
            const int cellBytes = 8, timeBytes = 12, floorsHere = FineDetachedForeground.NativeFloorCapacity;
            int area = catalog.Floors.Max(f => FineCellSet.Bytes(f.Bounds.Width * FineProjection.Scale, f.Bounds.Height * FineProjection.Scale));
            int name = 1 + CombatC0Kernel.MemberId(RunSimulationService.RunId(int.MaxValue), members - 1).Length;
            int monsterName = 1 + (room + ".content.monster.0000").Length, itemName = 1 + (edge + ".content.trap.0000").Length;
            int sighting = monsterName + cellBytes + 4 + timeBytes + 1, address = itemName + cellBytes + 1 + 1 + 4;
            int away = monsterName + cellBytes + timeBytes;
            int sets = 4 + members * 5;
            long map = (long)sets * area + 2L * members * name + (long)(1 + members) * ActiveOnOneFloor * sighting;
            // Monsters walk since step 8. Each one on the floor can be in the middle of a step (its target, three times, two
            // numbers and the six cells that a body of two by two feet holds) or wait for a free place (a time and the request).
            // The measured parties had monsters that stood still, so this comes on top.
            long walking = (long)ActiveOnOneFloor * Math.Max(cellBytes + 3 * 8 + 2 * 4 + 6 * cellBytes, 2 * 8 + monsterName + 12 + 3 * 4);
            // What outlasts a round of the fight: for each monster on the floor the help of a friend, its own shield, and one waiting time or mark.
            string longest = MonsterProfiles().OrderByDescending(id => id.Length).First();
            int lasting = 2 * (2 * monsterName + 1 + longest.Length + 4) + monsterName + 4, fighterRun = RunSimulationService.RunId(int.MaxValue).Length + 1;
            // Both of them name the monster and its giver, and the waiting time names it once more: five names with the run in front. In a room with a
            // boss nobody has more than two of them, because a shield is only for Skeletons and the order of the Warlord only for Goblinoids.
            // For each visitor: the fear of a Wight Lord, and the monster that attacked first. The mark that the fight has counted is one more byte.
            int feared = name + 1 + longest.Length + monsterName + fighterRun + 4, firstAttacker = name + monsterName + fighterRun;
            int visitors = members * (feared + firstAttacker) + 4 + 1;
            TestContext.WriteLine($"FIGHT feared={members * feared} first={members * firstAttacker + 5} together={visitors} names={2 * fighterRun * ActiveOnOneFloor}");
            long largest = map + (long)items * met + visitors + (long)ActiveOnOneFloor * (lasting + 5 * fighterRun) + (long)floorsHere * ActiveOnOneFloor * address + walking +
                2L * (ExpeditionMotionBytes + ExpeditionOtherBytes);

            // The level of each member and whether it is elite, and that again for everybody in the fight.
            largest += 5 * members + members + ActiveOnOneFloor;
            // Its goal and the floor of it, and how each deeper floor sounded: danger, reward, and how sure each of them is.
            largest += 4 + 4 + 4 + (floorsHere - 1) * (4 + 4 + 8 + 8);

            // What adventurers tell: every thing that the two largest floors can hold, with the longest names.
            var talk = progression.Visitors.Values;
            Assert.That(talk.MaximumThings, Is.GreaterThanOrEqualTo(FineLargestVisit.Production.Things.Sum()), Changed);
            long told = RunCheckpointCodec.Bytes(new DungeonReports(Enumerable.Range(0, talk.MaximumThings).Select(i => (new DungeonThing(
                room + ".content.monster." + i.ToString("0000", System.Globalization.CultureInfo.InvariantCulture), floor, longest, FinalLevel), talk.CertaintyPerMille.Length)),
                talk.MaximumReports, FinalLevel, int.MaxValue, FinalLevel).Write).Length;

            // The largest result of one visit, calculated with the real classes. Both roots hold one complete result beside the ten of the
            // history, and the save document holds all eleven.
            var visit = FineLargestVisit.Production;
            TestContext.WriteLine($"VISIT json={visit.Json} codec={visit.Codec} nodes={visit.Nodes} records={visit.Records} characters={visit.Characters} rooms={string.Join("+", visit.Rooms)} things={string.Join("+", visit.Things)}");
            var worst = new Dictionary<string, long> {
                [FineRecordKind.Primary] = PrimaryFixedBytes + memory + visit.Json + (long)items * stored,
                [FineRecordKind.PrimaryFloor] = PrimaryFloorStructureBytes + (long)ActiveOnOneFloor * assignment + (long)items * placement,
                [FineRecordKind.Runtime] = RuntimeFixedBytes + visit.Codec + (long)items * codec,
                [FineRecordKind.RuntimeFloor] = RuntimeFloorBytes,
                [FineRecordKind.PrimaryHistory] = visit.Json + 64, // The frame of the record.
                [FineRecordKind.History] = visit.Codec,
                [FineRecordKind.Continuity] = 64 + memory + (long)items * (monster + away) + told,
                [FineRecordKind.Apparatus] = 64 + (long)items * trap,
                [FineRecordKind.Expedition] = largest
            };
            foreach (var pair in worst)
                TestContext.WriteLine($"DERIVED {pair.Key} items={items} worst={pair.Value} limit={FineRecordKind.MaximumBytes(pair.Key, limits)} percent={100.0 * pair.Value / FineRecordKind.MaximumBytes(pair.Key, limits):F1}");
            TestContext.WriteLine($"ENTRY storedInPrimary={stored} monster={monster} met={met} memory={memory} trap={trap} placement={placement} assignment={assignment} codec={codec}");
            var over = worst.Where(p => p.Value * 2 > FineRecordKind.MaximumBytes(p.Key, limits)).Select(p => p.Key).ToArray();
            Assert.That(over, Is.Empty, "At most half of each limit. " + Changed);
            TestContext.WriteLine($"EXPEDITION sets={sets} area={area} map={map} sighting={sighting} address={address} away={away} told={told} walking={walking} largest={largest}");

            // The save document: the measured one, all visit results at their largest, and as many more things as the record cap leaves
            // beside the rooms of such a visit. A thing is placed, or it is stored. The things of the measured document grow too: each counts
            // completely once more, although a part of it was measured.
            int more = cap - visit.Rooms.Sum(rooms => FloorStructure + rooms * RoomStructure) - DocumentThings, things = more + DocumentThings, visits = history + 1;
            var (thingNodes, thingRecords) = LargestThing(room, edge, floor, longestCategory, options.OrderByDescending(o => o.Length).First(), serial);
            var document = new (string What, long Worst, long Limit)[] {
                ("bytes", DocumentBytes + memory + (long)visits * visit.Json + (long)things * (placement + Math.Max(stored, assignment + monster)), limits.DocumentBytes),
                ("nodes", DocumentNodes + (long)visits * visit.Nodes + (long)things * thingNodes, limits.DocumentNodes),
                ("records", DocumentRecords + (long)visits * visit.Records + (long)things * thingRecords, limits.DocumentRecords) };
            foreach (var (what, most, limit) in document)
                TestContext.WriteLine($"DOCUMENT {what} worst={most} limit={limit} percent={100.0 * most / limit:F1}");
            Assert.That(document.Where(item => item.Worst * 2 > item.Limit), Is.Empty, "At most half of each limit. " + Changed);

            // One whole save: both parties at that maximum, and every other record at its full limit. The runtime, its floors
            // and its histories count three times, because each party also keeps the runtime it entered with.
            const int floors = FineDetachedForeground.NativeFloorCapacity;
            long closure = limits.TemplateBytes + limits.PrimaryBytes + limits.ApparatusBytes + limits.ContinuityBytes +
                (long)floors * limits.PrimaryFloorBytes + (long)history * limits.PrimaryHistoryBytes +
                (1L + parties) * (limits.RuntimeBytes + floors * limits.RuntimeFloorBytes + history * limits.HistoryBytes + limits.FloorPageBytes) +
                parties * largest + (long)(history + 1) * FinishedPartyBytes;
            TestContext.WriteLine($"CLOSURE worst={closure} limit={limits.ClosureBytes} percent={100.0 * closure / limits.ClosureBytes:F1}");
            Assert.That(limits.ClosureBytes, Is.LessThanOrEqualTo(8000000), "Owner decision 2026-12-25.");
            Assert.That(closure, Is.LessThanOrEqualTo(limits.ClosureBytes), "A whole save with two such parties fits. " + Changed);
        }

        // The values and list entries of one thing in the document: its place in a room or in storage, its condition and what was paid.
        internal static (int Nodes, int Records) LargestThing(string room, string edge, string floor, string category, string option, SpatialSerializedInputLimits serial)
        {
            (int Nodes, int Records) Of(Action<ContractJsonWriter> write)
            {
                var writer = new ContractJsonWriter(serial); write(writer);
                var count = FineLargestVisit.Count(writer.Finish());
                return (count.Nodes, count.Records);
            }
            (int Nodes, int Records) Text(object value) { var count = FineLargestVisit.Count(Encoding.UTF8.GetBytes(SaveJson.Write(value))); return (count.Nodes, count.Records); }
            var parts = new[] {
                Text(new RoomContentAssignment { AssignmentId = room, RoomInstanceId = room, CategoryId = category, OptionId = option, RoomLocalPosition = new TileCoordinate(9, 9) }),
                Text(new ReturnedStructuralContent { AssignmentId = room, CategoryId = category, OptionId = option }),
                Of(w => MonsterContinuity.Write(w, new MonsterContinuityState(new[] { LargestMonster(room) }, true, true, LargestAchievements()))),
                Of(w => TrapApparatusState.InitializeUnproven(new[] { edge }).Write(w)),
                Of(w => FineNativeRoomContent.Write(w, new[] { new FineNativeRoomContent.Placement(edge, floor,
                    new FineDraftLocation { EdgeId = edge, EdgeLineage = new string('a', 64), Segment = 5, X = 4, Y = 4, QuarterTurns = 3 }, 25).ReturnToCustody() })) };
            // Every part at once, with the list entry of the thing itself: more than any real thing needs.
            return (parts.Sum(part => part.Nodes), parts.Sum(part => part.Records + 1));
        }

        internal static string[] MonsterProfiles() => Regex.Matches(File.ReadAllText("Assets/_Project/Resources/actual_level_combat.json"), "\"(combat\\.profile\\.monster\\.[a-z_]+)\"")
            .Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToArray();

        internal static MonsterContinuityRecord LargestMonster(string id)
        {
            string longest = MonsterProfiles().OrderByDescending(profile => profile.Length).First();
            var paid = Enumerable.Range(0, FinalProfiles).Select(i => new ProfilePayment(longest.Substring(1) + i, 100)).ToArray();
            return new MonsterContinuityRecord(id, FinalLevel, 999, false,
                new MonsterInvestment(25, 1, Enumerable.Repeat(20d, FinalLevel - 1), paid), false, paid[0].Id,
                new MonsterVisit(9999999, 999, 9999, 9999, 9999, 999, 9999, NoAttackReason.NobodyInReach));
        }

        internal static MonsterAchievement[] LargestAchievements() => Enumerable.Range(0, FinalProfiles)
            .Select(i => new MonsterAchievement("achievement.skeleton_warrior.damage_survived" + i, 9999)).ToArray();

        [Serializable] sealed class PolicyFile { public PolicyRow[] Records = null; }
        [Serializable] sealed class PolicyRow { public string CategoryId = null, OptionId = null; public int Policy = 0; }

        internal static (string Category, string Option, int Policy)[] JsonPolicies() => UnityEngine.JsonUtility.FromJson<PolicyFile>(
            File.ReadAllText("Assets/_Project/Data/Production/Save/structural_content_removal_policy.json")).Records.Select(r => (r.CategoryId, r.OptionId, r.Policy)).ToArray();
    }
}
#endif
