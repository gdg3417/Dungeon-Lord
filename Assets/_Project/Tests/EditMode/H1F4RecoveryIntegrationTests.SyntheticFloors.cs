#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Step 10 synthetic floor counts (revision 2, sections 5.3, 9.6 and 13.1). Gameplay stays at two floors. A real
    // two-floor save with full floors is copied floor by floor, and only the record format is exercised.
    public partial class H1F4RecoveryIntegrationTests
    {
        sealed class SyntheticFloors
        {
            internal SaveData Runtime;
            internal byte[] Primary;
            internal Dictionary<string, FineRootRecords.Counters> Counters;
            internal string Changed;
        }

        // Copies of the second floor, with their own ids, until the dungeon has this many floors. The global monster
        // and trap lists grow with the copies only when asked: they stay global until P2 (owner decision B).
        static SyntheticFloors Expand(OccupiedRootBench bench, int count, bool globals, bool change = false)
        {
            string Id(int floor) => floor == 1 ? bench.Second : "canonical.floor.n" + floor.ToString("0000", System.Globalization.CultureInfo.InvariantCulture);
            var wide = new SpatialSerializedInputLimits(1 << 28, 1 << 24, 1 << 22, 1 << 28, 8);
            var source = OccupiedRootBench.RuntimeOf(bench.Coordinator());
            var runtime = FineRootRecords.ReadFull(FineRootRecords.Full(source, FineCodecBounds.InProcess), FineCodecBounds.InProcess);
            string text = bench.PrimaryText();
            var split = FinePrimarySegments.Segment(Encoding.UTF8.GetBytes(text), wide);
            int second = Array.FindIndex(split.Floors, f => f.Id == bench.Second);
            Assert.That(second, Is.EqualTo(1));

            var floors = split.Floors.ToList();
            for (int floor = 2; floor < count; floor++)
                floors.Add(new FinePrimarySegments.Floor(Id(floor), floor, split.Floors[second].Segments.Select((segment, member) =>
                {
                    string copy = Encoding.UTF8.GetString(segment).Replace(bench.Second, Id(floor));
                    return Encoding.UTF8.GetBytes(member == 0 ? copy.Replace("\"FloorIndex\":1", "\"FloorIndex\":" + floor) : copy);
                }).ToArray()));
            if (change)
            {
                // One new payment on the second floor: its own text and counters change, nothing else does.
                int placements = Array.FindIndex(FinePrimarySegments.Members, m => m.Field == FineNativeRoomContent.Owner);
                string was = Encoding.UTF8.GetString(floors[second].Segments[placements]), now = Regex.Replace(was, "\"PaidMana\":1}", "\"PaidMana\":2}");
                Assert.That(now, Is.Not.EqualTo(was));
                var segments = floors[second].Segments.ToArray();
                segments[placements] = Encoding.UTF8.GetBytes(now);
                floors[second] = new FinePrimarySegments.Floor(bench.Second, 1, segments);
            }
            string primary = Encoding.UTF8.GetString(FinePrimarySegments.Reassemble(split.Skeleton, split.Points, floors, split.History));
            if (globals)
                foreach (string owner in new[] { "\"trapApparatus\":[", "\"monsterContinuity\":{\"FormatVersion\":3,\"Records\":[" })
                {
                    int start = primary.IndexOf(owner, StringComparison.Ordinal) + owner.Length;
                    var entries = new List<string>();
                    int at = start;
                    for (var match = Regex.Match(primary.Substring(at), "^\\{[^{}]*\\}"); match.Success; match = Regex.Match(primary.Substring(at), "^\\{[^{}]*\\}"))
                    { entries.Add(match.Value); at += match.Length; if (primary[at] == ',') at++; }
                    Assert.That(entries, Is.Not.Empty, owner);
                    var mine = entries.Where(e => e.Contains(bench.Second + ".")).ToArray();
                    entries.AddRange(Enumerable.Range(2, count - 2).SelectMany(floor => mine.Select(e => e.Replace(bench.Second, Id(floor)))));
                    primary = primary.Substring(0, start) + string.Join(",", entries.OrderBy(e => Regex.Match(e, "\"AssignmentId\":\"([^\"]+)\"").Groups[1].Value, StringComparer.Ordinal)) + primary.Substring(at);
                }

            T[] Copies<T>(T[] items, Func<T, string> floorOf, Action<T, int> set = null) => (items ?? Array.Empty<T>()).Concat(Enumerable.Range(2, count - 2)
                .SelectMany(floor => (items ?? Array.Empty<T>()).Where(item => floorOf(item) == bench.Second).Select(item =>
                {
                    var copy = JsonUtility.FromJson<T>(JsonUtility.ToJson(item).Replace(bench.Second, Id(floor)));
                    set?.Invoke(copy, floor);
                    return copy;
                }))).ToArray();
            var state = runtime.validatedCanonicalSpatialState;
            state.Floors = Copies(state.Floors, f => f.FloorInstanceId, (f, i) => f.FloorIndex = i);
            runtime.spatialFloors = state.Floors;
            state.LifecycleAndOwnership.Floors = Copies(state.LifecycleAndOwnership.Floors, f => f.FloorInstanceId).OrderBy(f => f.FloorInstanceId, StringComparer.Ordinal).ToArray();
            runtime.corridorContent.Assignments = Copies(runtime.corridorContent.Assignments, a => a.FloorInstanceId);
            runtime.corridorContent = PhaseFiveSaveContracts.Canonicalize(runtime.corridorContent);
            runtime.sharedFloorKnowledge.Records = Copies(runtime.sharedFloorKnowledge.Records, r => r.FloorInstanceId).OrderBy(r => r.FloorInstanceId, StringComparer.Ordinal).ToArray();
            return new SyntheticFloors {
                Runtime = runtime, Primary = Encoding.UTF8.GetBytes(primary), Changed = bench.Second,
                Counters = state.Floors.ToDictionary(f => f.FloorInstanceId, f => new FineRootRecords.Counters(
                    change && f.FloorInstanceId == bench.Second ? 100 : 10, 20, (30, 40, 50)), StringComparer.Ordinal)
            };
        }

        static OccupiedRootBench FullFloors(int steps)
        {
            var bench = OccupiedRootBench.Build(adverse: true);
            var fill = new StorageFill(bench);
            foreach (string floor in new[] { bench.First, bench.Second })
            {
                var bought = fill.Commit(fill.Replace(floor, fill.Sites(floor)));
                Assert.That(bought.IsSuccess, Is.True, bought.Reason);
            }
            for (int step = 0; step < steps; step++) { bench.Admit(); bench.Observe(1); }
            return bench;
        }

        // Five floors, each as full as a native second floor can be, with a run that reached all of them: the split
        // reassembles exactly and every record fits the production limits.
        [Test, Timeout(600000)]
        public void H1FineFiveSyntheticFullFloorsSplitExactlyAndFitEveryRecordLimit()
        {
            var bench = FullFloors(12);
            var limits = FineRootTestLimits.Production;
            var wide = new SpatialSerializedInputLimits(1 << 28, 1 << 24, 1 << 22, 1 << 28, 8);
            var five = Expand(bench, 5, globals: true);
            var sink = new CandidateRecordResolver(limits.Store);
            var main = FineRootRecords.Main(sink, five.Primary, five.Runtime, five.Counters, limits, wide);
            var read = FineRootRecords.ReadMain(sink, main.Primary, main.Runtime, limits);
            Assert.That(read.Floors, Is.EqualTo(5));
            CollectionAssert.AreEqual(five.Primary, read.Primary);
            Assert.That(FineRootRecords.Same(five.Runtime, read.Runtime, limits.Codec), Is.True);
            var basis = FineRootRecords.Basis(sink, five.Runtime, limits);
            var closure = FineRecordClosure.Compute(new[] { main.Primary, main.Runtime, basis }, sink, limits.Store);
            var over = new List<string>();
            foreach (var kind in closure.Records.GroupBy(r => r.Reference.Kind).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                int largest = kind.Max(r => r.Bytes.Length), limit = FineRecordKind.MaximumBytes(kind.Key, limits.Store);
                TestContext.WriteLine($"FIVE {kind.Key} count={kind.Count()} largest={largest} limit={limit} percent={100.0 * largest / limit:F1}");
                if (largest * 2 > limit) over.Add(kind.Key);
            }
            TestContext.WriteLine($"FIVE primaryText={five.Primary.Length} documentLimit={bench.Limits.MaximumInputBytes} closure={closure.Bytes} records={closure.Records.Count}");
            Assert.That(over, Is.Empty, "Above half its limit");
            Assert.That(five.Primary.Length, Is.LessThan(bench.Limits.MaximumInputBytes));
        }

        // Revision 2, 9.6: with test-scoped limits, what a root writes for one changed floor does not depend on the
        // number of floors. It is the same five records. Their size grows only until the floor's page is full (64
        // floors), and after that by one page reference for each further 64 floors.
        [Test, Timeout(600000)]
        public void H1FineOneChangedFloorWritesTheSameRecordsAtFiveHundredFloors()
        {
            var bench = FullFloors(4);
            var production = FineRootTestLimits.Production;
            string json = System.IO.File.ReadAllText(FineStoreLimitsLoader.ProductionPath);
            foreach (var (name, value) in new[] { ("MaximumClosureBytes", 1 << 28), ("MaximumStoreFiles", 4096) })
                json = Regex.Replace(json, "\"" + name + "\":[0-9]+", "\"" + name + "\":" + value);
            var loaded = FineStoreLimitsLoader.Load(json);
            Assert.That(loaded.IsSuccess, Is.True, loaded.Reason);
            var limits = new FineRootLimits(loaded.Limits, new FineCodecBounds(1 << 16, production.Codec.StringBytes));
            var wide = new SpatialSerializedInputLimits(1 << 28, 1 << 24, 1 << 22, 1 << 28, 8);
            var written = new Dictionary<int, (string[] Kinds, long Bytes, long Page)>();
            foreach (int count in new[] { 5, 64, 500 })
            {
                FineRecordClosure Capture(bool change)
                {
                    var floors = Expand(bench, count, globals: false, change: change);
                    var sink = new CandidateRecordResolver(limits.Store);
                    var main = FineRootRecords.Main(sink, floors.Primary, floors.Runtime, floors.Counters, limits, wide);
                    return FineRecordClosure.Compute(new[] { main.Primary, main.Runtime }, sink, limits.Store);
                }
                var before = Capture(false).Names();
                var after = Capture(true);
                var fresh = after.Records.Where(r => !before.Contains(r.Reference.Name)).ToArray();
                written[count] = (fresh.Select(r => r.Reference.Kind).OrderBy(k => k, StringComparer.Ordinal).ToArray(), fresh.Sum(r => (long)r.Bytes.Length),
                    fresh.Where(r => r.Reference.Kind == FineRecordKind.FloorPage).Sum(r => (long)r.Bytes.Length));
                TestContext.WriteLine($"FLOORS {count} records={after.Records.Count} closure={after.Bytes} rewritten={fresh.Length}/{written[count].Bytes}B page={written[count].Page}B " +
                    string.Join(" ", fresh.Select(r => $"{r.Reference.Kind}:{r.Bytes.Length}")));
            }
            var expected = new[] { FineRecordKind.FloorPage, FineRecordKind.Primary, FineRecordKind.PrimaryFloor, FineRecordKind.Runtime, FineRecordKind.RuntimeFloor }
                .OrderBy(k => k, StringComparer.Ordinal).ToArray();
            foreach (var pair in written) Assert.That(pair.Value.Kinds, Is.EqualTo(expected), pair.Key + " floors");
            Assert.That(written[500].Page, Is.LessThanOrEqualTo(production.Store.FloorPageBytes), "At most one full page");
            // Revision 2 estimated at most 1 KiB. The primary and the runtime each list every page, 60 bytes a reference,
            // and 500 floors have seven pages more than 64 floors.
            const int references = 2 * 7 * 60;
            Assert.That(written[500].Bytes - written[64].Bytes, Is.EqualTo(2 * references), "Beyond a full page only page references are added");
            Assert.That((written[500].Bytes - written[500].Page) - (written[5].Bytes - written[5].Page), Is.EqualTo(2 * references), "Apart from the page itself");
        }
    }
}
#endif
