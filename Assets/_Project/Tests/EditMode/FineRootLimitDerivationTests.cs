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
            "floor=0 space=60 branches=1\n" +
            "floor=1 space=80 branches=1\n" +
            "room=spatial.room.basic size=4x4 connections=3 content=2/2/2\n" +
            "room=spatial.room.large_chamber size=5x6 connections=3 content=4/4/4\n" +
            "room=spatial.room.rectangle size=3x5 connections=3 content=3/1/2\n" +
            "corridor=spatial.corridor.straight_stone length=1-6 width=1 content=0/1/1 slotTiles=2 slots=1 tiers=2\n" +
            "fixed=spatial.fixed.completion_terminal size=2x2\n" +
            "fixed=spatial.fixed.entrance_hall size=3x2\n" +
            "monsterLevel=5 longestOption=43 longestCategory=28 stored=ReturnToPlayerCustody:8\n" +
            "nativeCommands=FineReposition,FineStarter,FineRoomContent,FineFloorLayout\n";

        // Measured on the fullest native saves, storage excluded (step 10), with room for a run result at half its own limit.
        const int PrimaryFixedBytes = 8 * 1024, PrimaryFloorStructureBytes = 6 * 1024, RuntimeFixedBytes = 2 * 1024;
        // One room per floor is all native commands build today: the large chamber and six corridor traps.
        const int ActiveOnOneFloor = 18;
        // The smallest dungeon that can hold content: one floor, its lifecycle, two fixed structures, one room with its
        // semantics, three nodes and two edges. Everything else under the record cap can be stored items.
        const int SmallestStructure = 11;
        // One party inside, in 773 parties of long automatic play (Code-Review-Fixes-2026-12-22.md, section 3): the largest
        // movement part, the largest rest of a record, and the most places where members had stood. A finished party keeps
        // only its result; the largest measured is given in the same section.
        const int ExpeditionMotionBytes = 20 * 1024, ExpeditionOtherBytes = 19 * 1024, PlacesStoodInPlay = 753, FinishedPartyBytes = 16 * 1024;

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
            foreach (var f in catalog.Floors.OrderBy(f => f.FloorIndex)) text.Append($"floor={f.FloorIndex} space={f.FinalFloorSpaceCapacity} branches={f.OptionalBranchAllowance}\n");
            foreach (var r in catalog.Rooms.OrderBy(r => r.RoomDefinitionId, StringComparer.Ordinal))
                text.Append($"room={r.RoomDefinitionId} size={r.GrossFootprint.Width}x{r.GrossFootprint.Height} connections={r.MaximumConnectionCount} content={r.MonsterCapacity}/{r.TrapCapacity}/{r.LootCapacity}\n");
            foreach (var c in catalog.Corridors.OrderBy(c => c.CorridorDefinitionId, StringComparer.Ordinal))
                text.Append($"corridor={c.CorridorDefinitionId} length={c.MinimumLength}-{c.MaximumLength} width={c.Width} content={c.MonsterCapacity}/{c.TrapCapacity}/{c.LootCapacity} " +
                    $"slotTiles={Number("Resources/research_projects.json", "tilesPerPotentialTrapSlot")} slots={Number("Resources/research_projects.json", "initialTrapSlots")} " +
                    $"tiers={Number("Resources/research_projects.json", "corridorTrapCapacityTier")}\n");
            foreach (var s in catalog.FixedStructures.OrderBy(s => s.StructureDefinitionId, StringComparer.Ordinal))
                text.Append($"fixed={s.StructureDefinitionId} size={s.GrossFootprint.Width}x{s.GrossFootprint.Height}\n");
            string longestCategory = policy.Select(p => p.Category).OrderByDescending(c => c.Length).First();
            text.Append($"monsterLevel={Number("Resources/monster_progression.json", "MaximumLevel")} longestOption={options.Max(o => o.Length)} longestCategory={longestCategory.Length} " +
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
            MonsterContinuityState Monsters(int count) => new MonsterContinuityState(Enumerable.Range(0, count).Select(i => new MonsterContinuityRecord(
                room + ".content.monster." + i.ToString("0000", System.Globalization.CultureInfo.InvariantCulture), 5, 999, false,
                new MonsterInvestment(25, 1, new double[] { 2, 3, 4, 5 }))).ToArray(), true, true);
            int monster = Text(w => MonsterContinuity.Write(w, Monsters(2))) - Text(w => MonsterContinuity.Write(w, Monsters(1)));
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

            // A party of five in the dungeon remembers every fine cell it has seen, for itself and for each member, and every
            // place each member stood. On the largest floor of today's native commands: one room, the two fixed structures
            // and two corridors. Bodies are two cells wide, so a tile holds 16 places and each open side between tiles 4 more.
            const int cellBytes = 8, corridors = 2;
            int parties = Number("Resources/living_dungeon_foreground_v2.json", "GameplayPartyCapacity"), members = Number("Data/Bootstrap/run_simulation_config.json", "MaxPartySize");
            var areas = catalog.FixedStructures.Select(s => (s.GrossFootprint.Width, s.GrossFootprint.Height)).ToList();
            areas.Add(catalog.Rooms.Select(r => (r.GrossFootprint.Width, r.GrossFootprint.Height)).OrderByDescending(r => r.Width * r.Height).First());
            int length = catalog.Corridors.Max(c => c.MaximumLength);
            for (int i = 0; i < corridors; i++) areas.Add((1, length));
            int cells = areas.Sum(a => a.Width * a.Height) * FineProjection.Scale * FineProjection.Scale;
            int places = areas.Sum(a => (a.Width * FineProjection.Scale - 1) * (a.Height * FineProjection.Scale - 1)) + corridors * 2 * (FineProjection.Scale - 1);
            int Place(int run) => 1 + CombatC0Kernel.MemberId(RunSimulationService.RunId(run), members - 1).Length + cellBytes;
            long known = (long)(1 + members) * cells * cellBytes, condition = (long)items * monster;
            long inPlay = known + (long)PlacesStoodInPlay * Place(999999) + condition + ExpeditionMotionBytes + ExpeditionOtherBytes;
            long largest = known + (long)members * places * Place(int.MaxValue) + condition + ExpeditionMotionBytes + ExpeditionOtherBytes;

            var worst = new Dictionary<string, long> {
                [FineRecordKind.Primary] = PrimaryFixedBytes + limits.PrimaryHistoryBytes / 2 + (long)items * stored,
                [FineRecordKind.PrimaryFloor] = PrimaryFloorStructureBytes + (long)ActiveOnOneFloor * assignment + (long)items * placement,
                [FineRecordKind.Runtime] = RuntimeFixedBytes + limits.HistoryBytes / 4 + (long)items * codec,
                [FineRecordKind.Continuity] = 64 + (long)items * monster,
                [FineRecordKind.Apparatus] = 64 + (long)items * trap,
                [FineRecordKind.Expedition] = inPlay
            };
            foreach (var pair in worst)
                TestContext.WriteLine($"DERIVED {pair.Key} items={items} worst={pair.Value} limit={FineRecordKind.MaximumBytes(pair.Key, limits)} percent={100.0 * pair.Value / FineRecordKind.MaximumBytes(pair.Key, limits):F1}");
            TestContext.WriteLine($"ENTRY storedInPrimary={stored} monster={monster} trap={trap} placement={placement} assignment={assignment} codec={codec}");
            var over = worst.Where(p => p.Value * 2 > FineRecordKind.MaximumBytes(p.Key, limits)).Select(p => p.Key).ToArray();
            Assert.That(over, Is.Empty, "At most half of each limit. " + Changed);
            TestContext.WriteLine($"EXPEDITION cells={cells} places={members * places} inPlay={inPlay} largest={largest} percent={100.0 * largest / limits.ExpeditionBytes:F1}");
            Assert.That(largest, Is.LessThanOrEqualTo(limits.ExpeditionBytes), "Even a party that stood everywhere fits. " + Changed);

            // One whole save: both parties at that maximum, and every other record at its full limit. The runtime, its floors
            // and its histories count three times, because each party also keeps the runtime it entered with.
            const int floors = FineDetachedForeground.NativeFloorCapacity;
            long closure = limits.TemplateBytes + limits.PrimaryBytes + limits.ApparatusBytes + limits.ContinuityBytes +
                (long)floors * limits.PrimaryFloorBytes + (long)history * limits.PrimaryHistoryBytes +
                (1L + parties) * (limits.RuntimeBytes + floors * limits.RuntimeFloorBytes + history * limits.HistoryBytes + limits.FloorPageBytes) +
                parties * largest + (long)(history + 1) * FinishedPartyBytes;
            TestContext.WriteLine($"CLOSURE worst={closure} limit={limits.ClosureBytes} percent={100.0 * closure / limits.ClosureBytes:F1}");
            Assert.That(closure, Is.LessThanOrEqualTo(limits.ClosureBytes), "A whole save with two such parties fits. " + Changed);
        }

        [Serializable] sealed class PolicyFile { public PolicyRow[] Records = null; }
        [Serializable] sealed class PolicyRow { public string CategoryId = null, OptionId = null; public int Policy = 0; }

        static (string Category, string Option, int Policy)[] JsonPolicies() => UnityEngine.JsonUtility.FromJson<PolicyFile>(
            File.ReadAllText("Assets/_Project/Data/Production/Save/structural_content_removal_policy.json")).Records.Select(r => (r.CategoryId, r.OptionId, r.Policy)).ToArray();
    }
}
#endif
