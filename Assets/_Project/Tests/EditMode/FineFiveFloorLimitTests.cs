#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;
using Derivation = DungeonBuilder.M0.Tests.EditMode.FineRootLimitDerivationTests;
using Fixture = DungeonBuilder.M0.Tests.EditMode.DetachedCanonicalWriteAuthorityTests.Fixture;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // The sizes for the save format of five floors, which is not built yet. They belong to Review 10
    // (docs/planning/native-root-format/Review-10-Packet-2027-01-02.md). The entries are made by the writers of the game where the new format
    // keeps an entry, and counted by hand where it changes one. Nothing in the game reads this file. When the format is built,
    // FineRootLimitDerivationTests takes over and this file goes.
    public class FineFiveFloorLimitTests
    {
        // Approved: GD80 for floors 1 and 2, the design of step 2 for floors 3 to 5. Z2 of 2027-01-02: 640 parts.
        static readonly (int Width, int Height, int Space)[] Floors = { (12, 12, 60), (14, 14, 80), (16, 16, 115), (18, 18, 150), (22, 22, 210) };
        // Hallway tiles on each floor, from the design. A little more than what the search below finds.
        static readonly int[] HallwayTiles = { 20, 25, 36, 48, 65 };
        const int Parts = 640, FloorStructure = 7, RoomStructure = 4, Told = 320, Parties = 5, Visits = 10;
        // Names of things and of their explanations in one visit result: 9 kinds of things and 3 rooms today. Room for more kinds of both families.
        const int VisitNames = 64, VisitNameLength = 64;
        // What stays fixed for a party from its entry: mana, heat, the finished research and the open floors. 39 projects have 1,162 characters today.
        const int EntryFacts = 4 * 1024;
        // Room for the reports of each floor in step 4: eight numbers, and sixteen reasons with a name of 64 letters and a number.
        const int FloorReport = 8 * 8 + 16 * (64 + 8);
        // The measured movement and fight (39 KiB together) stand for a floor of today, which holds at most 36 things. They grow with the floor and
        // count twice. Measured again on 2026-12-25 with 24 things on a floor they were 12 KiB. In proportion that is 51 KiB for 101 things,
        // and the fifth floor gets 219 KiB here.
        const int MeasuredThings = 36;

        sealed class Most
        {
            internal int Things, Monsters, Traps, Loot, Rooms, Tiles, Parts;
        }

        static Most MostOn(int space, (int Tiles, int Monsters, int Traps, int Loot)[] kinds, int fixedTiles, int longest, int slotTiles, int slots, int hallLoot)
        {
            var most = new Most();
            int SlotsOf(int tiles) => tiles == 0 ? 0 : Math.Min((tiles - 1) / slotTiles + 1, slots);
            void Fill(int kind, int free, int rooms, int monsters, int traps, int loot)
            {
                if (rooms > 0) for (int halls = 0; halls <= rooms + 1 && halls <= free; halls++)
                {
                    int spare = free - halls, more = Math.Min(spare / slotTiles, halls * (SlotsOf(longest) - SlotsOf(1)));
                    int allTraps = traps + halls * SlotsOf(1) + more, allLoot = loot + halls * hallLoot, things = monsters + allTraps + allLoot;
                    most.Things = Math.Max(most.Things, things); most.Monsters = Math.Max(most.Monsters, monsters);
                    most.Traps = Math.Max(most.Traps, allTraps); most.Loot = Math.Max(most.Loot, allLoot); most.Rooms = Math.Max(most.Rooms, rooms);
                    most.Tiles = Math.Max(most.Tiles, Math.Min(free, halls * longest));
                    most.Parts = Math.Max(most.Parts, FloorStructure + RoomStructure * rooms + things);
                }
                for (int next = kind; next < kinds.Length; next++)
                    if (kinds[next].Tiles <= free) Fill(next, free - kinds[next].Tiles, rooms + 1, monsters + kinds[next].Monsters, traps + kinds[next].Traps, loot + kinds[next].Loot);
            }
            Fill(0, space - fixedTiles, 0, 0, 0, 0);
            return most;
        }

        static int Json(object value) => UnityEngine.JsonUtility.ToJson(value).Length + 1;

        [Test]
        public void TheSaveOfFiveFullFloorsStaysBelowTheLimitOfTheOwner()
        {
            var production = FineRootTestLimits.Production;
            var catalog = Fixture.Create(null).Production.Catalog;
            var progression = MonsterProgressionRules.Load();
            var wide = new SpatialSerializedInputLimits(1 << 26, 1 << 22, 1 << 20, 1 << 26, 8);
            int Text(Action<ContractJsonWriter> write) { var writer = new ContractJsonWriter(wide); write(writer); return writer.Finish().Length; }

            // ---- How much fits on each floor ----------------------------------------------------
            var corridor = catalog.Corridors.Single();
            var kinds = catalog.Rooms.Select(r => (r.GrossFootprint.Width * r.GrossFootprint.Height, r.MonsterCapacity, r.TrapCapacity, r.LootCapacity))
                .Append((5 * 5, 3, 3, 3)).ToArray(); // The Intermediate Chamber of step 3.
            var most = Floors.Select(floor => MostOn(floor.Space, kinds, catalog.FixedStructures.Sum(s => s.GrossFootprint.Width * s.GrossFootprint.Height),
                corridor.MaximumLength, 2, 3, corridor.LootCapacity)).ToArray();
            string Row(Func<Most, int> of) => string.Join("/", most.Select(of)) + "=" + most.Sum(of);
            TestContext.WriteLine($"MOST things={Row(m => m.Things)} monsters={Row(m => m.Monsters)} traps={Row(m => m.Traps)} loot={Row(m => m.Loot)} rooms={Row(m => m.Rooms)} " +
                $"tiles={Row(m => m.Tiles)} parts={Row(m => m.Parts)}");
            Assert.That(most.Select(m => m.Things), Is.EqualTo(new[] { 26, 36, 54, 71, 101 }), "The table in section 6 of the design.");
            Assert.That(most.Select(m => m.Parts), Is.EqualTo(new[] { 45, 59, 85, 110, 156 }), "The table in section 6 of the design.");
            Assert.That(most.Sum(m => m.Parts), Is.LessThanOrEqualTo(Parts));
            int smallest = Parts - FloorStructure - RoomStructure;

            // ---- One thing ------------------------------------------------------------------------
            const string floorId = "canonical.floor.04";
            string room = floorId + ".room.player.0000", edge = floorId + ".edge.native.00000000";
            string Numbered(string start, int i) => start + i.ToString("0000", CultureInfo.InvariantCulture);
            string option = Derivation.JsonPolicies().Select(p => p.Option).OrderByDescending(o => o.Length).First();
            string category = Derivation.JsonPolicies().Select(p => p.Category).OrderByDescending(c => c.Length).First();
            string profile = Derivation.MonsterProfiles().OrderByDescending(id => id.Length).First();
            RoomContentAssignment InRoom(int i) => new RoomContentAssignment { AssignmentId = Numbered(room + ".content.monster.", i), RoomInstanceId = room, CategoryId = category,
                OptionId = option, Sequence = 9999, RoomLocalPosition = new TileCoordinate(9, 9) };
            CorridorContentAssignment InHall(int i) => new CorridorContentAssignment { AssignmentId = Numbered(edge + ".content.trap.", i), CategoryId = category, OptionId = option,
                Sequence = 9999, FloorInstanceId = floorId, OptionalBranchId = edge, EdgeId = edge, Tile = new TileCoordinate(21, 21) };
            MonsterContinuityState Monsters(int count) => new MonsterContinuityState(Enumerable.Range(0, count).Select(i =>
                Derivation.LargestMonster(Numbered(room + ".content.monster.", i))).ToArray(), true, true, Derivation.LargestAchievements());
            int monster = Text(w => MonsterContinuity.Write(w, Monsters(2))) - Text(w => MonsterContinuity.Write(w, Monsters(1)));
            int memory = Text(w => MonsterContinuity.Write(w, Monsters(1))) - monster;
            int trap = Text(w => TrapApparatusState.InitializeUnproven(new[] { edge + ".content.trap.0000", edge + ".content.trap.0001" }).Write(w)) -
                Text(w => TrapApparatusState.InitializeUnproven(new[] { edge + ".content.trap.0000" }).Write(w)) + 4;
            int placement = Text(w => FineNativeRoomContent.Write(w, new[] { new FineNativeRoomContent.Placement(edge + ".content.trap.0000", floorId,
                new FineDraftLocation { EdgeId = edge, EdgeLineage = new string('a', 64), Segment = 5, X = 4, Y = 4, QuarterTurns = 3 }, 25).ReturnToCustody() }));
            int returned = Json(new ReturnedStructuralContent { AssignmentId = Numbered(room + ".content.monster.", 0), CategoryId = category, OptionId = option, Sequence = 9999,
                RemovalDisposition = StructuralContentRemovalDisposition.ReturnToPlayerCustody });
            int returnedCodec = 1 + 3 * 5 + (room + ".content.monster.0000").Length + category.Length + option.Length + 8 + 4;
            int inRoom = Json(InRoom(0)), inHall = Json(InHall(0));
            const int cell = 8, time = 12;
            int monsterName = 1 + (room + ".content.monster.0000").Length, itemName = 1 + (edge + ".content.trap.0000").Length;
            int away = monsterName + cell + time, sighting = monsterName + cell + 4 + time + 1, address = itemName + cell + 1 + 1 + 4;
            // A thing on a floor that the party has finished: name, kind, class and level, what it was worth, whether it was reached and beaten, its room.
            int finished = itemName + 2 + 1 + profile.Length + 4 + 4 + 1 + 4;
            TestContext.WriteLine($"ENTRY monster={monster} memory={memory} trap={trap} placement={placement} returned={returned} returnedCodec={returnedCodec} inRoom={inRoom} inHall={inHall} " +
                $"away={away} sighting={sighting} address={address} finished={finished}");

            // ---- One floor ------------------------------------------------------------------------
            SavedSpatialFloor FloorOf(Most m)
            {
                string Room(int i) => Numbered(floorId + ".room.player.", i);
                string Hall(int i) => floorId + ".edge.native." + i.ToString("00000000", CultureInfo.InvariantCulture);
                int halls = m.Rooms + 1, left = m.Tiles;
                int Take() { int now = Math.Min(left, corridor.MaximumLength); left -= now; return now; }
                return new SavedSpatialFloor {
                    FloorInstanceId = floorId, FloorDefinitionId = "spatial.floor.05", FloorIndex = 4, ActivationState = FloorActivationState.Inactive,
                    Layout = new FloorSpatialLayout { FloorId = floorId,
                        Rooms = Enumerable.Range(0, m.Rooms).Select(i => new RoomSpatialInstance { RoomInstanceId = Room(i), RoomDefinitionId = "spatial.room.intermediate_chamber",
                            FloorId = floorId, Anchor = new TileCoordinate(21, 21), Orientation = CardinalOrientation.Ninety }).ToArray(),
                        Nodes = Enumerable.Range(0, m.Rooms + 2).Select(i => new FloorRouteNode { NodeId = Room(i) + ".node", FloorId = floorId, Kind = (FloorRouteNodeKind)2, RoomInstanceId = Room(i) }).ToArray(),
                        Edges = Enumerable.Range(0, halls).Select(i => new FloorRouteEdge { EdgeId = Hall(i), CorridorDefinitionId = corridor.CorridorDefinitionId, FloorId = floorId,
                            SourceNodeId = Room(i) + ".node", DestinationNodeId = Room(i) + ".node", OptionalBranchId = Hall(i), Classification = (RouteClassification)1,
                            ConnectionKind = (FloorRouteConnectionKind)2, AuthoredGeometry = new AuthoredRouteGeometry {
                                SourcePointId = "north.0", DestinationPointId = "south.0", Passage = Enumerable.Repeat(new TileCoordinate(21, 21), Take()).ToArray() } }).ToArray() },
                    FixedStructures = Enumerable.Range(0, 2).Select(i => new SavedFixedSpatialStructure { FixedStructureInstanceId = floorId + ".fixed.completion",
                        FixedStructureDefinitionId = "spatial.fixed.completion_terminal", FloorInstanceId = floorId, Kind = (FixedSpatialStructureKind)2, Anchor = new TileCoordinate(21, 21) }).ToArray(),
                    RoomContents = new FloorRoomContentState { Assignments = Array.Empty<RoomContentAssignment>(), NextSequence = 9999,
                        RoomSemantics = Enumerable.Range(0, m.Rooms).Select(i => new CanonicalRoomSemantics { RoomInstanceId = Room(i), LegacyRoomOriginKind = (LegacyRoomOriginKind)3 }).ToArray() } };
            }
            int investment = Json(new StructuralInvestmentRecord { StructureId = edge, ConstructionMana = 9999.75, RenovationMana = 9999.75 });
            int lifecycle = Json(new FloorStructuralIdentityLifecycle { FloorInstanceId = floorId, NextNativeRoomOrdinal = 9999, NextNativeEdgeOrdinal = 99999999 });
            int branch = Json(new BranchKnowledgeRecord { FloorInstanceId = floorId, OptionalBranchId = edge, EdgeId = edge, TopologyFingerprint = new string('a', 64),
                PerceivedIncentive = -0.0012345678901234567, PerceivedDanger = -0.0012345678901234567, Confidence = -0.0012345678901234567, LastConfirmedRunId = "run-2147483647" });
            var bounds = new FineCodecBounds(Parts, production.Codec.StringBytes);
            // One more thing on a floor in the binary record. Columns and rocks of step 3 are things for rooms (plan of milestone 4).
            int Binary(int inRooms, int inHalls)
            {
                var floor = FloorOf(new Most { Rooms = 1, Tiles = 2 });
                floor.RoomContents.Assignments = Enumerable.Range(0, inRooms).Select(InRoom).ToArray();
                var save = new SaveData { validatedCanonicalSpatialState = new DetachedCanonicalSpatialSaveState { Floors = new[] { floor } },
                    corridorContent = new CorridorContentAuthority { Assignments = Enumerable.Range(0, inHalls).Select(InHall).ToArray() } };
                save.validatedCanonicalSpatialState.LifecycleAndOwnership.Floors = new[] { new FloorStructuralIdentityLifecycle { FloorInstanceId = floorId } };
                var w = new FineCodecWriter();
                FineRuntimeCodec.WriteFloor(w, new FineCodecCapture(bounds), save, floorId);
                return w.Payload().Length;
            }
            int binaryRoom = Binary(2, 0) - Binary(1, 0), binaryHall = Binary(0, 2) - Binary(0, 1);
            TestContext.WriteLine($"BINARY inRoom={binaryRoom} inHall={binaryHall}");
            Assert.That(binaryRoom, Is.GreaterThan(100).And.LessThan(inRoom), "Shorter than its text, and really written.");
            var structures = new List<(int Json, int Codec, int Nodes, int Records)>();
            for (int f = 0; f < most.Length; f++)
            {
                var m = most[f];
                Assert.That(m.Tiles, Is.LessThanOrEqualTo(HallwayTiles[f]));
                m.Tiles = HallwayTiles[f];
                var floor = FloorOf(m);
                int json = Json(floor) + lifecycle + branch + (2 * m.Rooms + 2) * investment;
                // The codec of the whole floor, with every thing. Things of each kind are counted at their most, which is more than fits together.
                floor.RoomContents.Assignments = Enumerable.Range(0, m.Monsters + m.Traps + m.Loot).Select(InRoom).ToArray();
                var runtime = new SaveData { validatedCanonicalSpatialState = new DetachedCanonicalSpatialSaveState { Floors = new[] { floor } } };
                runtime.validatedCanonicalSpatialState.LifecycleAndOwnership.Floors = new[] { new FloorStructuralIdentityLifecycle { FloorInstanceId = floorId } };
                runtime.corridorContent = new CorridorContentAuthority { Assignments = Array.Empty<CorridorContentAssignment>() };
                var writer = new FineCodecWriter();
                FineRuntimeCodec.WriteFloor(writer, new FineCodecCapture(bounds), runtime, floorId);
                int codec = writer.Payload().Length + branch + m.Traps * Math.Max(0, binaryHall - binaryRoom);
                var count = FineLargestVisit.Count(Encoding.UTF8.GetBytes(SaveJson.Write(FloorOf(m))));
                structures.Add((json, codec, count.Nodes + 32 + (2 * m.Rooms + 2) * 4, count.Records + 8 + 2 * m.Rooms));
            }

            // ---- One visit: every name once -------------------------------------------------------
            int things = most.Sum(m => m.Things), rooms = most.Sum(m => m.Rooms), loot = most.Sum(m => m.Loot);
            var outcome = (RunOutcomeRecord)FineLargestVisit.Filled(typeof(RunOutcomeRecord));
            outcome.FeedbackTagKeys = Enumerable.Repeat(new string('a', 48), 5).ToArray();
            outcome.LootBreakdown = Enumerable.Range(0, 16).Select(_ => (RunLootDropRecord)FineLargestVisit.Filled(typeof(RunLootDropRecord))).ToArray();
            outcome.RoomResolutions = Enumerable.Range(0, rooms).Select(_ => (RunRoomResolutionSummary)FineLargestVisit.Filled(typeof(RunRoomResolutionSummary))).ToArray();
            // Four lists of everything and one of each room, each with the kind and its explanation. Two rolls for each loot, found and carried out.
            int numbers = 5 * 2 * (things + rooms) + 2 * 2 * loot;
            string plain = SaveJson.Write(outcome);
            int visitJson = plain.Length + VisitNames * (VisitNameLength + 3) + 3 * numbers;
            var outcomeWriter = new FineCodecWriter();
            FineRuntimeCodec.W_RunOutcomeRecord(outcomeWriter, new FineCodecCapture(bounds), outcome);
            int visitCodec = outcomeWriter.Frame(FineRecordKind.History, FineRecordKind.Version).Length + VisitNames * (VisitNameLength + 5) + 4 * numbers;
            var visitCount = FineLargestVisit.Count(Encoding.UTF8.GetBytes(plain));
            int visitNodes = visitCount.Nodes + VisitNames + numbers, visitRecords = visitCount.Records + VisitNames + numbers;
            TestContext.WriteLine($"VISIT json={visitJson} codec={visitCodec} nodes={visitNodes} records={visitRecords} numbers={numbers} withoutLists={plain.Length}");

            // ---- The records ------------------------------------------------------------------------
            // Columns and rocks of step 3 are things without a condition. All parts that a floor does not need could be rocks on this one floor.
            int placed = Math.Max(inRoom, inHall) + placement;
            long PrimaryFloor(int f, int rocks) => 256 + structures[f].Json + (most[f].Monsters + most[f].Traps + most[f].Loot + rocks) * (long)placed + most[f].Monsters * (long)monster + most[f].Traps * (long)trap;
            long RuntimeFloor(int f, int rocks) => 64 + structures[f].Codec + rocks * (long)binaryRoom;
            long Condition(int f) => 256 + most[f].Monsters * (long)(monster + away) + most[f].Traps * (long)trap;
            long PrimaryStorage(int stored) => 256 + stored * (long)(returned + monster + placement);
            long Primary = Derivation.PrimaryFixedBytes + memory + visitJson;
            long Runtime(int stored) => Derivation.RuntimeFixedBytes + visitCodec + stored * (long)returnedCodec;
            long told = RunCheckpointCodec.Bytes(new DungeonReports(Enumerable.Range(0, Told).Select(i => (new DungeonThing(Numbered(room + ".content.monster.", i), floorId, profile,
                Derivation.FinalLevel), progression.Visitors.Values.CertaintyPerMille.Length)), progression.Visitors.Values.MaximumReports, Derivation.FinalLevel, int.MaxValue, Derivation.FinalLevel).Write).Length;
            long Continuity(int stored) => 256 + memory + told + Floors.Length * FloorReport + stored * (long)Math.Max(monster, trap);

            const int members = 5;
            int run = RunSimulationService.RunId(int.MaxValue).Length + 1, name = 1 + CombatC0Kernel.MemberId(RunSimulationService.RunId(int.MaxValue), members - 1).Length;
            long Party(int f, int rocks)
            {
                int monsters = most[f].Monsters, here = most[f].Monsters + most[f].Traps + most[f].Loot;
                int area = FineCellSet.Bytes(Floors[f].Width * FineProjection.Scale, Floors[f].Height * FineProjection.Scale), sets = 4 + members * 5;
                long map = (long)sets * area + 2L * members * name + (1L + members) * monsters * sighting;
                long walking = (long)monsters * Math.Max(cell + 3 * 8 + 2 * 4 + 6 * cell, 2 * 8 + monsterName + 12 + 3 * 4);
                int lasting = 2 * (2 * monsterName + 1 + profile.Length + 4) + monsterName + 4;
                long fight = monsters * (long)(lasting + 5 * run + 1) + members * (long)(name + 1 + profile.Length + monsterName + run + 4 + name + monsterName + run) + 5;
                long measured = 2L * (Derivation.ExpeditionMotionBytes + Derivation.ExpeditionOtherBytes) * Math.Max(MeasuredThings, here) / MeasuredThings;
                // F2 of Review 10: for the branch of a finished floor also what was known of it at the entry, and the two fingerprints that are compared.
                long before = Enumerable.Range(0, f).Sum(g => (most[g].Monsters + most[g].Traps + most[g].Loot) * (long)finished + most[g].Rooms * 32L + 512 + branch + 2 * 68);
                // What stood on the open floors at the entry, for the result: the kinds of things as numbers, room by room in their order.
                long ahead = VisitNames * (VisitNameLength + 5) + 4L * (things + rooms + rocks) + Floors.Length * 64;
                return EntryFacts + members * 6 + 12 + 4 * 24 + map + walking + fight + measured + before + ahead + (here + rocks) * (long)address;
            }

            long Most(Func<int, long> of) => Enumerable.Range(0, Floors.Length).Max(of);
            // On floor f the other parts can be rocks. The floors above it need at least themselves and one room each.
            int Rocks(int f) => Parts - most[f].Parts - f * (FloorStructure + RoomStructure);
            var worst = new (string Kind, long Worst, int Now)[] {
                ("template", 5413, production.Store.TemplateBytes), ("primary", Primary, production.Store.PrimaryBytes), ("primary-floor", Most(f => PrimaryFloor(f, Rocks(f))), production.Store.PrimaryFloorBytes),
                ("primary-storage", PrimaryStorage(smallest), 0), ("primary-history", visitJson + 64, production.Store.PrimaryHistoryBytes), ("runtime", Runtime(smallest), production.Store.RuntimeBytes),
                ("runtime-floor", Most(f => RuntimeFloor(f, Rocks(f))), production.Store.RuntimeFloorBytes), ("floor-condition", Most(Condition), 0), ("history", visitCodec, production.Store.HistoryBytes),
                ("expedition", Most(f => Party(f, Rocks(f))), production.Store.ExpeditionBytes), ("continuity", Continuity(smallest), production.Store.ContinuityBytes) };
            long Up(long value, long step) => (value + step - 1) / step * step;
            foreach (var (kind, value, now) in worst) TestContext.WriteLine($"RECORD {kind} worst={value} limit={Up(2 * value, 8192)} today={now}");
            for (int f = 0; f < Floors.Length; f++)
                TestContext.WriteLine($"FLOOR {f + 1} structure={structures[f].Json} primary={PrimaryFloor(f, 0)} runtime={RuntimeFloor(f, 0)} condition={Condition(f)} party={Party(f, 0)}");

            // ---- The whole save ---------------------------------------------------------------------
            // F1 of Review 10: the player builds while parties are inside. So the versions that five parties keep count on their own, whatever stands now:
            // each party has its floor full, and on it every rock that could stand there while the other four floors only exist. Now so many floors
            // are full, the others have only what nobody can remove and one small room, and every other part is a stored monster.
            var bare = new Most { Rooms = 1, Tiles = 2 * corridor.MaximumLength, Monsters = 3 };
            var bareFloor = FloorOf(bare);
            long bareJson = Json(bareFloor) + lifecycle + branch + 4L * investment;
            bareFloor.RoomContents.Assignments = Enumerable.Range(0, bare.Monsters).Select(InRoom).ToArray();
            var bareRuntime = new SaveData { validatedCanonicalSpatialState = new DetachedCanonicalSpatialSaveState { Floors = new[] { bareFloor } },
                corridorContent = new CorridorContentAuthority { Assignments = Array.Empty<CorridorContentAssignment>() } };
            bareRuntime.validatedCanonicalSpatialState.LifecycleAndOwnership.Floors = new[] { new FloorStructuralIdentityLifecycle { FloorInstanceId = floorId } };
            var bareWriter = new FineCodecWriter();
            FineRuntimeCodec.WriteFloor(bareWriter, new FineCodecCapture(bounds), bareRuntime, floorId);
            long bareNow = 576 + bareJson + bare.Monsters * (long)(placed + 2 * monster + away) + bareWriter.Payload().Length + branch;
            int exist = (Floors.Length - 1) * FloorStructure, free = Parts - most.Sum(m => m.Parts);
            long Versions(Func<int, int> rocks) => Enumerable.Range(0, Floors.Length).Sum(f => Party(f, rocks(f)) + RuntimeFloor(f, rocks(f)) + Condition(f));
            long versions = Versions(f => Parts - most[f].Parts - exist);
            TestContext.WriteLine($"VERSIONS withoutRocks={Versions(_ => 0)} with{free}Rocks={Versions(_ => free)} withAllRocks={versions} bareFloor={bareNow}");
            var whole = new List<(int Floors, long Bytes, int Records)>();
            for (int full = 0; full <= Floors.Length; full++)
            {
                int stored = Parts - most.Take(full).Sum(m => m.Parts) - (Floors.Length - full) * FloorStructure;
                long floorsNow = Enumerable.Range(0, full).Sum(f => PrimaryFloor(f, 0) + RuntimeFloor(f, 0) + Condition(f)) + (Floors.Length - full) * bareNow;
                long fixedSum = 5413 + 8192 + 24576 + Primary + PrimaryStorage(stored) + Runtime(stored) + Continuity(stored) + Visits * (visitJson + 64L + visitCodec) +
                    floorsNow + (Visits + 1L) * Derivation.FinishedPartyBytes;
                long sum = fixedSum + versions;
                whole.Add((full, sum, 7 + 2 * Visits + 3 * Floors.Length + 3 * Parties + Visits + 1));
                TestContext.WriteLine($"SAVE full={full} stored={stored} bytes={sum} part={7798784.0 / sum:0.000} floors={floorsNow} versions={versions} with{free}Rocks={fixedSum + Versions(_ => free)}");
            }
            // Owner decision on Review 10: the limit of the whole save stays, and for it alone one and a half times the largest case is enough.
            const long Closure = 7798784;
            long largest = whole.Max(item => item.Bytes);
            TestContext.WriteLine($"CLOSURE largest={largest} limit={Closure} part={(double)Closure / largest:0.000} records={whole.Max(item => item.Records)}");

            // ---- The save document --------------------------------------------------------------------
            var (thingNodes, thingRecords) = Derivation.LargestThing(room, edge, floorId, category, option, wide);
            long documentBytes = whole.Select(item => item.Floors).Max(full => Primary + PrimaryStorage(Math.Min(smallest, Parts - most.Take(full).Sum(m => m.Parts))) +
                Visits * (visitJson + 1L) + Enumerable.Range(0, full).Sum(f => PrimaryFloor(f, 0)) + (Floors.Length - full) * bareNow + 8192L * 4 / 3 + 64);
            long documentNodes = Derivation.DocumentNodes + (Visits + 1L) * visitNodes + Parts * (long)thingNodes + structures.Sum(s => s.Nodes);
            long documentRecords = Derivation.DocumentRecords + (Visits + 1L) * visitRecords + Parts * (long)thingRecords + structures.Sum(s => s.Records);
            TestContext.WriteLine($"DOCUMENT bytes={documentBytes} limit={Up(2 * documentBytes, 65536)} nodes={documentNodes} limit={Up(2 * documentNodes, 16384)} records={documentRecords} limit={Up(2 * documentRecords, 16384)}");

            Assert.That(3 * largest, Is.LessThanOrEqualTo(2 * Closure), "Owner decision of 2027-01-02 on F1 of Review 10.");
            Assert.That(2 * whole.Max(item => item.Records), Is.LessThan(production.Store.StoreFiles), "The save and the one before it.");
        }
    }
}
#endif
