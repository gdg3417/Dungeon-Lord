#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // The largest result that one visit can have, made from the content rules and the real classes. A result names every room and
    // everything on the way up to five times, so it grows with the dungeon. FineRootLimitDerivationTests derives the limits from it,
    // and H1FineTheLargestVisitResultFitsItsRecord compares it with real visits to two full floors.
    internal sealed class FineLargestVisit
    {
        // No text of a visit result is longer, apart from the names that are filled in exactly. No number is longer than these.
        internal const int LongestText = 48;
        const double LongestNumber = -0.0012345678901234567;
        const int LongestInteger = -1234567890;

        internal readonly RunOutcomeRecord Outcome;
        internal readonly int Json, Codec, Nodes, Records, Characters;
        internal readonly int[] Things, Rooms;

        // Every way to fill one floor, as numbers of (room kind) and of things in hallways, without those that another one exceeds.
        sealed class Filling
        {
            internal List<(int Monsters, int Traps, int Loot)> Rooms = new List<(int, int, int)>();
            internal int HallTraps, HallLoot;
            internal int Things => Rooms.Sum(room => room.Monsters + room.Traps + room.Loot) + HallTraps + HallLoot;
        }

        static FineLargestVisit production;
        internal static FineLargestVisit Production => production ??= new FineLargestVisit();

        FineLargestVisit()
        {
            var catalog = DetachedCanonicalWriteAuthorityTests.Fixture.Create(null).Production.Catalog;
            int Number(string path, string name) => Regex.Matches(File.ReadAllText("Assets/_Project/" + path), "\"" + name + "\"\\s*:\\s*([0-9]+)")
                .Cast<Match>().Max(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
            var corridor = catalog.Corridors.Single();
            int fixedTiles = catalog.FixedStructures.Sum(s => s.GrossFootprint.Width * s.GrossFootprint.Height);
            int slotTiles = Number("Resources/research_projects.json", "tilesPerPotentialTrapSlot");
            int slots = Number("Resources/research_projects.json", "initialTrapSlots") + Number("Resources/research_projects.json", "corridorTrapCapacityTier");
            int Traps(int tiles) => tiles == 0 ? 0 : Math.Min((tiles - 1) / slotTiles + 1, slots);

            // The hallways form a tree: one more than there are rooms.
            var floors = catalog.Floors.OrderBy(f => f.FloorIndex).Take(FineDetachedForeground.NativeFloorCapacity).Select(floor =>
            {
                var found = new List<Filling>();
                void Fill(int kind, int free, List<(int, int, int)> rooms)
                {
                    if (rooms.Count > 0) for (int used = 0; used <= rooms.Count + 1; used++)
                    {
                        if (used * corridor.MinimumLength > free) break;
                        int spare = free - used, traps = used * Traps(1), lengths = used;
                        // Each further slot needs the same number of tiles, so it does not matter which hallway gets it.
                        int more = Math.Min(spare / slotTiles, used * (Traps(corridor.MaximumLength) - Traps(1)));
                        found.Add(new Filling { Rooms = rooms.ToList(), HallTraps = traps + more, HallLoot = used * corridor.LootCapacity });
                    }
                    for (int next = kind; next < catalog.Rooms.Length; next++)
                    {
                        var room = catalog.Rooms[next];
                        int tiles = room.GrossFootprint.Width * room.GrossFootprint.Height;
                        if (tiles > free) continue;
                        Fill(next, free - tiles, rooms.Append((room.MonsterCapacity, room.TrapCapacity, room.LootCapacity)).ToList());
                    }
                }
                Fill(0, floor.FinalFloorSpaceCapacity - fixedTiles, new List<(int, int, int)>());
                // Only fillings that can lead to the largest result.
                return found.GroupBy(f => (f.Rooms.Count, Monsters: f.Rooms.Sum(r => r.Monsters), Traps: f.Rooms.Sum(r => r.Traps) + f.HallTraps, Loot: f.Rooms.Sum(r => r.Loot) + f.HallLoot, f.HallLoot))
                    .Where(g => !found.Any(o => o.Rooms.Count >= g.Key.Count && o.Things > g.First().Things && o.Rooms.Sum(r => r.Loot) + o.HallLoot >= g.Key.Loot &&
                        o.Rooms.Sum(r => r.Monsters) >= g.Key.Monsters && o.Rooms.Sum(r => r.Traps) + o.HallTraps >= g.Key.Traps))
                    .Select(g => g.OrderByDescending(f => f.Rooms.Sum(r => r.Traps)).First()).ToArray();
            }).ToArray();
            Things = floors.Select(floor => floor.Max(f => f.Things)).ToArray();
            Rooms = floors.Select(floor => floor.Max(f => f.Rooms.Count)).ToArray();

            IEnumerable<Filling[]> Both(int floor) => floor == floors.Length ? new[] { new Filling[0] } :
                floors[floor].SelectMany(f => Both(floor + 1).Select(rest => rest.Prepend(f).ToArray()));
            foreach (var pair in Both(0))
            {
                var outcome = Result(pair);
                int bytes = SaveJson.Write(outcome).Length;
                if (bytes > Json) { Json = bytes; Outcome = outcome; }
            }
            var writer = new FineCodecWriter();
            FineRuntimeCodec.W_RunOutcomeRecord(writer, new FineCodecCapture(FineRootTestLimits.Bounds), Outcome);
            Codec = writer.Frame(FineRecordKind.History, FineRecordKind.Version).Length;
            (Nodes, Records, Characters) = Count(Encoding.UTF8.GetBytes(SaveJson.Write(Outcome)));
        }

        // What reading a text counts: its values, the entries of its lists, and the characters of its names and texts.
        internal static (int Nodes, int Records, int Characters) Count(byte[] json)
        {
            Assert.That(ContractJson.TryParse(json, SpatialSerializedInputLimits.Unbounded(true), new SpatialIssueCollector(8), out var root), Is.True);
            int nodes = 0, records = 0, characters = 0;
            var open = new Stack<ContractJsonNode>(new[] { root });
            while (open.Count != 0)
            {
                var node = open.Pop();
                nodes++;
                if (node.Kind == ContractJsonKind.String) characters += node.Text.Length;
                if (node.Kind == ContractJsonKind.Object) foreach (var field in node.Fields) { characters += field.Key.Length; open.Push(field.Value); }
                if (node.Kind == ContractJsonKind.Array) foreach (var item in node.Items) { records++; open.Push(item); }
            }
            return (nodes, records, characters);
        }

        static string Longest(string category)
        {
            string path = "Assets/_Project/Data/Production/Save/structural_content_removal_policy.json";
            return Regex.Matches(File.ReadAllText(path), "\"OptionId\"\\s*:\\s*\"([^\"]+)\"").Cast<Match>().Select(m => m.Groups[1].Value)
                .Where(option => MvpDungeonPlacementIds.TryGetCategoryForOption(option, out string of) && of == category).OrderByDescending(o => o.Length).First();
        }

        static readonly string Monster = Longest(MvpDungeonPlacementIds.MonsterCategoryId), Trap = Longest(MvpDungeonPlacementIds.TrapCategoryId),
            Loot = Longest(MvpDungeonPlacementIds.LootNodeCategoryId);

        static RunOutcomeRecord Result(Filling[] floors)
        {
            const string option = "placement.option.", explanation = "ui.mvp_placement_effects.explanation.";
            string room = MvpDungeonPlacementIds.BasicRoomOptionId;
            MvpPlacementEffectsSummary Effects(IEnumerable<string> ids)
            {
                var value = (MvpPlacementEffectsSummary)Filled(typeof(MvpPlacementEffectsSummary));
                value.ContributingOptionIds = ids.ToArray();
                value.EffectLocalizationKeys = value.ContributingOptionIds.Select(id => explanation + id.Substring(option.Length)).ToArray();
                return value;
            }
            IEnumerable<string> Names(int monsters, int traps, int loot) =>
                Enumerable.Repeat(Monster, monsters).Concat(Enumerable.Repeat(Trap, traps)).Concat(Enumerable.Repeat(Loot, loot));
            var rooms = floors.SelectMany(floor => floor.Rooms).Select(r => Names(r.Monsters, r.Traps, r.Loot).Prepend(room).ToArray()).ToArray();
            var halls = Names(0, floors.Sum(f => f.HallTraps), floors.Sum(f => f.HallLoot)).ToArray();
            string[] all = rooms.SelectMany(names => names).Concat(halls).ToArray();
            string lootFile = File.ReadAllText("Assets/_Project/Data/Bootstrap/loot_config.json");
            string[] items = Regex.Matches(lootFile, "\"id\"\\s*:\\s*\"(loot\\.item\\.[^\"]+)\"").Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
            int rolls = Regex.Matches(lootFile, "\"maxRollCount\"\\s*:\\s*([0-9]+)").Cast<Match>().Max(m => int.Parse(m.Groups[1].Value));
            string[] found = Enumerable.Repeat(items.OrderByDescending(id => id.Length).First(), rolls * all.Count(id => id == Loot)).ToArray();

            var outcome = (RunOutcomeRecord)Filled(typeof(RunOutcomeRecord));
            outcome.FeedbackTagKeys = new[] { "run.feedback.success", "run.feedback.high_heat", "run.feedback.low_mana", "run.feedback.heat_crisis", "run.feedback.strong_mana_reserve" };
            outcome.ConfiguredRoutePlacementEffects = Effects(all);
            outcome.ReachedRoutePlacementEffects = Effects(all);
            outcome.ClearedRewardPlacementEffects = Effects(all);
            outcome.CompositionOutcomeSummary.PlacementEffects = Effects(all);
            outcome.RoomResolutions = rooms.Select(names =>
            {
                var value = (RunRoomResolutionSummary)Filled(typeof(RunRoomResolutionSummary));
                value.LocalPlacementEffects = Effects(names);
                return value;
            }).ToArray();
            outcome.LootSummary.GeneratedItemIds = found;
            outcome.LootExtractionSummary.ExtractedItemIds = found.ToArray(); // What is not carried out is lost, so both lists together have no more.
            outcome.LootBreakdown = items.Select(id =>
            {
                var value = (RunLootDropRecord)Filled(typeof(RunLootDropRecord));
                value.LootId = id; value.NameKey = id + ".name";
                return value;
            }).ToArray();
            return outcome;
        }

        // The class with the longest number and the longest text in every place.
        internal static object Filled(Type type)
        {
            object made = Activator.CreateInstance(type);
            foreach (var field in type.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                if (field.IsLiteral || field.IsInitOnly || field.IsNotSerialized) continue;
                var kind = field.FieldType;
                field.SetValue(made, kind == typeof(string) ? new string('a', LongestText) : kind == typeof(double) ? LongestNumber :
                    kind == typeof(int) ? LongestInteger : kind == typeof(long) ? (long)LongestInteger * 1000000 : kind == typeof(bool) ? false :
                    kind.IsArray ? Array.CreateInstance(kind.GetElementType(), 0) :
                    kind.IsClass ? Filled(kind) : throw new NotSupportedException(field.Name));
            }
            return made;
        }
    }
}
#endif
