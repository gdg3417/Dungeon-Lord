using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>One monster, trap or loot node, as adventurers tell of it or as it really is.</summary>
    internal readonly struct DungeonThing : IEquatable<DungeonThing>
    {
        internal readonly string Id, Floor, Kind; // The kind is the class of a monster, or the option of any other thing.
        internal readonly int Level; // 0 for everything that is not a monster.
        internal DungeonThing(string id, string floor, string kind, int level) { Id = id; Floor = floor; Kind = kind; Level = level; }
        public bool Equals(DungeonThing other) => Id == other.Id && Floor == other.Floor && Kind == other.Kind && Level == other.Level;
        public override bool Equals(object other) => other is DungeonThing thing && Equals(thing);
        public override int GetHashCode() => Id?.GetHashCode() ?? 0;
    }

    /// <summary>What is known about the dungeon outside of it (design of step 3, section 3). It never changes: every event gives a new
    /// one. Only what a returning party reached is in it, so nothing else can decide who comes.</summary>
    internal sealed class DungeonReports
    {
        internal const string Invalid = "fine.reports.invalid";
        internal static readonly DungeonReports None = new DungeonReports(Array.Empty<(DungeonThing, int)>(), 0, 0, 0, 0);

        internal readonly IReadOnlyList<(DungeonThing Thing, int Confirmed)> Things; // In the order of their names.
        internal readonly int Returned; // How many parties have told something.
        internal readonly int MissingLevel; // The highest level of the parties that are known to be missing. 0: none.
        internal readonly int LostVisit, LostLevel; // A lost party of which nobody knows yet. 0: none.

        internal DungeonReports(IEnumerable<(DungeonThing, int)> things, int returned, int missingLevel, int lostVisit, int lostLevel)
        {
            Things = Array.AsReadOnly(things.ToArray());
            Returned = returned; MissingLevel = missingLevel; LostVisit = lostVisit; LostLevel = lostLevel;
        }

        /// <summary>The reports after a party has ended.</summary>
        /// <param name="met">What it reached, as it found it. Null when nobody returned.</param>
        /// <param name="floors">The floors on which it was.</param>
        /// <param name="now">Everything that stands in the dungeon at this moment.</param>
        /// <param name="laterEnded">Whether a party that came after it has already ended.</param>
        internal DungeonReports After(int visit, int highestLevel, IEnumerable<DungeonThing> met, IReadOnlyCollection<string> floors,
            IReadOnlyDictionary<string, DungeonThing> now, bool laterEnded, VisitorRules rules)
        {
            var things = Things;
            int returned = Returned, missing = MissingLevel, lostVisit = LostVisit, lostLevel = LostLevel;
            if (met != null)
            {
                // The warning that was there before ends. What becomes known below is a new one.
                missing = 0;
                returned = Math.Min(rules.Values.MaximumReports, returned + 1);
                // Forget first, then tell.
                var told = new SortedDictionary<string, (DungeonThing Thing, int Confirmed)>(StringComparer.Ordinal);
                foreach (var item in things)
                    if (!floors.Contains(item.Thing.Floor) || now.TryGetValue(item.Thing.Id, out var there) && there.Floor == item.Thing.Floor)
                        told.Add(item.Thing.Id, item);
                foreach (var thing in met.OrderBy(item => item.Id, StringComparer.Ordinal))
                {
                    if (!now.ContainsKey(thing.Id)) continue; // Sold or stored in the meantime.
                    bool known = told.TryGetValue(thing.Id, out var before);
                    if (!known && told.Count >= rules.Values.MaximumThings) continue;
                    bool same = known && before.Thing.Kind == thing.Kind && before.Thing.Level == thing.Level;
                    told[thing.Id] = (thing, same ? Math.Min(rules.Values.CertaintyPerMille.Length, before.Confirmed + 1) : 1);
                }
                things = told.Values.ToArray();
            }
            if (lostVisit != 0 && lostVisit < visit) { missing = Math.Max(missing, lostLevel); lostVisit = lostLevel = 0; }
            if (met == null)
            {
                if (laterEnded) missing = Math.Max(missing, highestLevel);
                else { lostVisit = visit; lostLevel = highestLevel; }
            }
            return new DungeonReports(things, returned, missing, lostVisit, lostLevel);
        }

        /// <summary>Whether something is no longer as it is told: another class or level, another floor, or not there.</summary>
        internal static bool IsChanged(DungeonThing told, IReadOnlyDictionary<string, DungeonThing> now) =>
            !now.TryGetValue(told.Id, out var there) || !there.Equals(told);

        internal static bool IsTrap(string kind) => MvpDungeonPlacementIds.TryGetCategoryForOption(kind, out string category) && category == MvpDungeonPlacementIds.TrapCategoryId;
        internal static bool IsLoot(string kind) => MvpDungeonPlacementIds.TryGetCategoryForOption(kind, out string category) && category == MvpDungeonPlacementIds.LootNodeCategoryId;

        /// <summary>The monster that decides how dangerous a floor sounds, or null: the highest level times certainty, and at the same
        /// product the higher level.</summary>
        internal (DungeonThing Thing, int Danger, int Certainty)? Strongest(string floor, IReadOnlyDictionary<string, DungeonThing> now, MonsterProgressionRules rules) =>
            Things.Where(item => item.Thing.Level > 0 && item.Thing.Floor == floor).Select(item => (item.Thing,
                    Danger: Math.Min(rules.MaximumLevel, item.Thing.Level + (rules.IsAdvanced(item.Thing.Kind) ? rules.Visitors.Values.AdvancedClassLevels : 0)),
                    Certainty: rules.Visitors.Certainty(item.Confirmed, IsChanged(item.Thing, now))))
                .OrderByDescending(item => item.Danger * item.Certainty).ThenByDescending(item => item.Danger).ThenBy(item => item.Thing.Id, StringComparer.Ordinal)
                .Select(item => ((DungeonThing, int, int)?)item).FirstOrDefault();

        /// <summary>One danger, one reward and one certainty of each for every open floor, the first floor first.</summary>
        internal FloorTalk[] Describe(IReadOnlyList<string> floors, IReadOnlyDictionary<string, DungeonThing> now, MonsterProgressionRules rules,
            Func<string, int> lootValue)
        {
            var visitors = rules.Visitors;
            var values = visitors.Values;
            return floors.Select((floor, ordinal) =>
            {
                var here = Things.Where(item => item.Thing.Floor == floor).ToArray();
                int Sure((DungeonThing Thing, int Confirmed) item) => visitors.Certainty(item.Confirmed, IsChanged(item.Thing, now));
                var traps = here.Where(item => IsTrap(item.Thing.Kind)).ToArray();
                int trapLevels = Math.Min(values.MaximumTrapLevels, traps.Length * values.TrapLevels);
                int danger = 0, certainty = 0, weight = 0;
                if (Strongest(floor, now, rules) is var (_, level, sure))
                { danger = Math.Min(rules.MaximumLevel, level + trapLevels); certainty = sure; weight = level * sure; }
                else if (trapLevels > 0) { danger = trapLevels; certainty = traps.Max(Sure); weight = danger * certainty; }
                if (ordinal == 0 && MissingLevel > 0)
                {
                    // One more monster, so to speak. Traps add nothing to it, because it says nothing about what is inside.
                    int warned = Math.Min(rules.MaximumLevel, MissingLevel + values.MissingLevels), known = values.MissingCertaintyPercent * (VisitorRules.Certain / 100);
                    int before = Strongest(floor, now, rules)?.Danger ?? trapLevels;
                    if (warned * known > weight || warned * known == weight && warned > before) { danger = warned; certainty = known; }
                }
                long reward = 0, rewardWeight = 0;
                foreach (var item in here.Where(item => IsLoot(item.Thing.Kind)))
                { int value = lootValue(item.Thing.Kind); reward += value; rewardWeight += (long)value * Sure(item); }
                return new FloorTalk(danger, certainty / (double)VisitorRules.Certain, (int)Math.Min(values.MaximumReward, reward),
                    reward == 0 ? 0 : rewardWeight / (double)reward / VisitorRules.Certain);
            }).ToArray();
        }

        internal void Write(BinaryWriter writer)
        {
            writer.Write(Things.Count);
            foreach (var (thing, confirmed) in Things)
            { writer.Write(thing.Id); writer.Write(thing.Floor); writer.Write(thing.Kind); writer.Write(thing.Level); writer.Write(confirmed); }
            writer.Write(Returned); writer.Write(MissingLevel); writer.Write(LostVisit); writer.Write(LostLevel);
        }

        /// <summary>Reads what <see cref="Write"/> wrote, and refuses what the rules cannot leave behind.</summary>
        /// <param name="mayBeLost">Whether a visit can be over without anybody knowing yet.</param>
        internal static DungeonReports Read(BinaryReader reader, MonsterProgressionRules rules, ICollection<string> floors, Func<int, bool> mayBeLost)
        {
            var values = rules.Visitors.Values;
            int count = reader.ReadInt32();
            if (count < 0 || count > values.MaximumThings) throw new InvalidDataException(Invalid);
            var things = new (DungeonThing Thing, int Confirmed)[count];
            for (int i = 0; i < count; i++)
            {
                var thing = new DungeonThing(reader.ReadString(), reader.ReadString(), reader.ReadString(), reader.ReadInt32());
                int confirmed = reader.ReadInt32();
                if (thing.Id.Length == 0 || i > 0 && string.CompareOrdinal(things[i - 1].Thing.Id, thing.Id) >= 0 || !floors.Contains(thing.Floor) ||
                    (thing.Level == 0 ? !IsTrap(thing.Kind) && !IsLoot(thing.Kind) : !rules.TryGetStats(thing.Kind, thing.Level, out _)) ||
                    confirmed < 1 || confirmed > values.CertaintyPerMille.Length) throw new InvalidDataException(Invalid);
                things[i] = (thing, confirmed);
            }
            var result = new DungeonReports(things, reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            bool Level(int level) => level >= 1 && level <= rules.Visitors.MaximumLevel;
            if (result.Returned < 0 || result.Returned > values.MaximumReports || count > 0 && result.Returned == 0 ||
                result.MissingLevel != 0 && !Level(result.MissingLevel) ||
                (result.LostVisit == 0 ? result.LostLevel != 0 : !Level(result.LostLevel) || !mayBeLost(result.LostVisit)))
                throw new InvalidDataException(Invalid);
            return result;
        }
    }
}
