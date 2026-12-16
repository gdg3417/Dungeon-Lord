#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.Structures;
using NUnit.Framework;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Native retention (2026-12-16): the occupied root's runtime record is exact, whatever JsonUtility
    // writes, and every runtime field is either serialized, carried by its own root channel, or excluded
    // with a reason.
    public partial class H1F4RecoveryIntegrationTests
    {
        const BindingFlags ExactAny = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;

        static byte[] ExactRecord(SaveData runtime) => ExactInvoke<byte[]>("RecordRuntime", runtime);
        static SaveData ExactRead(byte[] record) => ExactInvoke<SaveData>("ReadRuntime", record);

        static T ExactInvoke<T>(string name, object argument)
        {
            try { return (T)typeof(FineDetachedForeground).GetMethod(name, ExactAny).Invoke(null, new[] { argument }); }
            catch (TargetInvocationException error) { throw error.InnerException; }
        }

        static long ExactBits(double value) => BitConverter.DoubleToInt64Bits(value);

        // A runtime shaped as every coordinator runtime is: decoded from the codec, with the four absent
        // research members and the validated spatial view bound as CopyRuntime binds them.
        static SaveData ExactRuntime(double mana, double heat)
        {
            var runtime = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(new SaveData()));
            runtime.researchPending = null; runtime.researchProgress = null;
            runtime.researchBlueprint = null; runtime.lastOfflineSummary = null;
            var spatial = JsonUtility.FromJson<DetachedCanonicalSpatialSaveState>(
                JsonUtility.ToJson(new DetachedCanonicalSpatialSaveState { Authority = new CanonicalSpatialAuthorityMarker() }));
            runtime.validatedCanonicalSpatialState = spatial;
            runtime.canonicalSpatialAuthority = spatial.Authority;
            runtime.spatialFloors = spatial.Floors;
            runtime.structureRuntime.ManaReserve = mana;
            runtime.structureRuntime.Heat = heat;
            return runtime;
        }

        // Doubles the codec text does not reproduce bit for bit (the defect the growth diagnosis found).
        static List<double> ExactCodecLosses(int wanted)
        {
            var lost = new List<double>();
            var random = new System.Random(20261216);
            var candidates = new[] { 1.0520000000001327, 1.0520000000001329 }
                .Concat(Enumerable.Range(0, 200000).Select(_ => random.NextDouble() * Math.Pow(10, random.Next(-3, 7))));
            foreach (double value in candidates)
            {
                var back = JsonUtility.FromJson<StructureRuntimeState>(JsonUtility.ToJson(new StructureRuntimeState { ManaReserve = value }));
                if (ExactBits(back.ManaReserve) != ExactBits(value)) lost.Add(value);
                if (lost.Count == wanted) break;
            }
            return lost;
        }

        [Test]
        public void OccupiedRootRuntimeRecordIsBitExactWhereTheCodecIsNot()
        {
            var lost = ExactCodecLosses(8);
            TestContext.WriteLine($"codec-lossy doubles found: {lost.Count} ({string.Join(", ", lost.Select(v => v.ToString("R")))})");
            var values = lost.Concat(new[] { 0d, -0d, 1d / 3d, Math.PI * 1e5, double.Epsilon, 1.0520000000001327 }).ToArray();
            foreach (double value in values)
            {
                var live = ExactRuntime(value, values[values.Length - 1 - Array.IndexOf(values, value)]);
                var restored = ExactRead(ExactRecord(live));
                Assert.That(ExactBits(restored.structureRuntime.ManaReserve), Is.EqualTo(ExactBits(value)), value.ToString("R"));
                Assert.That(ExactBits(restored.structureRuntime.Heat), Is.EqualTo(ExactBits(live.structureRuntime.Heat)));
                Assert.That(FineExactRuntime.Difference(live, restored), Is.Null);
                CollectionAssert.AreEqual(ExactRecord(live), ExactRecord(restored), "Re-capture of a restoration is byte-identical");
            }
            Assert.That(lost, Is.Not.Empty, "The workload must exercise a double the codec text alone loses");
        }

        [Test]
        public void ManaReserveLastBitChangesTheRecordAndIsRestored()
        {
            foreach (double value in ExactCodecLosses(4).Concat(new[] { 1.0520000000001327 }))
            {
                double next = BitConverter.Int64BitsToDouble(ExactBits(value) ^ 1);
                var first = ExactRuntime(value, 0);
                var second = ExactRuntime(next, 0);
                CollectionAssert.AreNotEqual(ExactRecord(first), ExactRecord(second), "The last bit of ManaReserve changes the root identity");
                Assert.That(ExactBits(ExactRead(ExactRecord(second)).structureRuntime.ManaReserve), Is.EqualTo(ExactBits(next)));
                Assert.That(FineExactRuntime.Difference(first, second), Is.EqualTo("runtime.structureRuntime.ManaReserve"));
                var heat = ExactRuntime(value, value);
                var flipped = ExactRuntime(value, next);
                CollectionAssert.AreNotEqual(ExactRecord(heat), ExactRecord(flipped), "The last bit of Heat changes the root identity");
            }
        }

        [Test]
        public void MalformedExactTableAndUncarriedMembersFailClosed()
        {
            var live = ExactRuntime(1.0520000000001327, 2.5);
            byte[] record = ExactRecord(live);
            Assert.That(() => ExactRead(record.Take(record.Length - 4).ToArray()),
                Throws.InstanceOf<EndOfStreamException>().Or.InstanceOf<InvalidDataException>(), "Truncated table");
            Assert.That(() => ExactRead(record.Concat(BitConverter.GetBytes(0L)).ToArray()),
                Throws.InstanceOf<EndOfStreamException>().Or.InstanceOf<InvalidDataException>(), "Trailing bytes after the table");
            var table = FineExactRuntime.Collect(new[] { ((object)ExactRuntime(1, 2), (object)ExactRuntime(1, 2)) });
            Assert.Throws<InvalidDataException>(() => FineExactRuntime.Apply(new object[] { ExactRuntime(1, 2) },
                new FineExactRuntime.Table(new long[] { 1 }, table.Nulls)), "Fewer values than the decoded shape");
            Assert.Throws<InvalidDataException>(() => FineExactRuntime.Apply(new object[] { ExactRuntime(1, 2) },
                new FineExactRuntime.Table(new long[100000], table.Nulls)), "More values than the decoded shape");
            Assert.Throws<InvalidDataException>(() => FineExactRuntime.Apply(new object[] { ExactRuntime(1, 2) },
                new FineExactRuntime.Table(table.Floats, table.Nulls.Take(1).ToArray())), "Fewer null flags than the decoded shape");
            Assert.Throws<InvalidDataException>(() => FineExactRuntime.Apply(new object[] { ExactRuntime(1, 2) },
                new FineExactRuntime.Table(table.Floats, table.Nulls.Concat(new[] { false }).ToArray())), "More null flags than the decoded shape");
            // One table has one encoding: a set padding bit in the packed null flags is refused.
            var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
            { writer.Write(0); writer.Write(1); writer.Write((byte)0x02); }
            Assert.Throws<InvalidDataException>(() => FineExactRuntime.Read(new BinaryReader(new MemoryStream(stream.ToArray())), 1024));

            live.livingDungeon = new LivingDungeonState();
            Assert.Throws<InvalidOperationException>(() => ExactRecord(live), "A coordinator runtime never holds the host living dungeon");
            live.livingDungeon = null;
            var restored = ExactRead(ExactRecord(live));
            restored.structureRuntime.Heat = BitConverter.Int64BitsToDouble(ExactBits(2.5) + 1);
            Assert.That(FineExactRuntime.Difference(live, restored), Is.EqualTo("runtime.structureRuntime.Heat"));
            restored.structureRuntime.Heat = 2.5;
            restored.runHistory.LatestOutcome = new RunOutcomeRecord { RunId = "run.x" };
            Assert.That(FineExactRuntime.Difference(live, restored), Does.StartWith("runtime.runHistory.LatestOutcome"));
        }

        // JsonUtility reads every nested null string, array, list or class back as a non-null value. Sustained
        // play reached such a state (runHistory.LatestOutcome.AdventurerAttractionSummary, run 41), which the
        // codec-independent check refused at capture. The exact table now carries the nulls.
        [Test]
        public void NestedNullsAreRestoredExactlyByTheRootAndByEveryFork()
        {
            var live = ExactRuntime(1.0520000000001327, 2.5);
            live.runHistory.LatestOutcome = new RunOutcomeRecord { RunId = "run.null-summary", AdventurerAttractionSummary = null };
            live.runHistory.RecentOutcomes = new[] { live.runHistory.LatestOutcome, new RunOutcomeRecord { RunId = null } };
            var text = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(live));
            Assert.That(text.runHistory.LatestOutcome.AdventurerAttractionSummary, Is.Not.Null, "The codec alone cannot hold the null");
            Assert.That(text.runHistory.RecentOutcomes[1].RunId, Is.EqualTo(string.Empty), "The codec alone cannot hold a null string");

            var restored = ExactRead(ExactRecord(live));
            Assert.That(restored.runHistory.LatestOutcome.AdventurerAttractionSummary, Is.Null);
            Assert.That(restored.runHistory.RecentOutcomes[1].RunId, Is.Null);
            Assert.That(FineExactRuntime.Difference(live, restored), Is.Null);
            CollectionAssert.AreEqual(ExactRecord(live), ExactRecord(restored), "Re-capture of a restoration is byte-identical");

            // The null is part of the root identity.
            var present = ExactRuntime(1.0520000000001327, 2.5);
            present.runHistory.LatestOutcome = new RunOutcomeRecord { RunId = "run.null-summary", AdventurerAttractionSummary = new RunAdventurerAttractionSummary() };
            present.runHistory.RecentOutcomes = new[] { present.runHistory.LatestOutcome, new RunOutcomeRecord { RunId = null } };
            CollectionAssert.AreNotEqual(ExactRecord(live), ExactRecord(present));
            Assert.That(FineExactRuntime.Difference(live, present), Does.StartWith("runtime.runHistory.LatestOutcome.AdventurerAttractionSummary"));

            // Every live-path fork (CopyRuntime) is exact too: bits and nulls.
            var fork = ExactInvoke<SaveData>("CopyRuntime", live);
            Assert.That(FineExactRuntime.Difference(live, fork), Is.Null);
            Assert.That(ExactBits(fork.structureRuntime.ManaReserve), Is.EqualTo(ExactBits(1.0520000000001327)));
            Assert.That(fork.runHistory.LatestOutcome.AdventurerAttractionSummary, Is.Null);
            Assert.That(ReferenceEquals(fork.runHistory, live.runHistory), Is.False, "A fork shares no mutable state with its source");
            foreach (double lossy in ExactCodecLosses(4))
            {
                var source = ExactRuntime(lossy, lossy);
                Assert.That(FineExactRuntime.Difference(source, ExactInvoke<SaveData>("CopyRuntime", source)), Is.Null, lossy.ToString("R"));
            }
        }

        // Every field reachable from SaveData is serialized by the codec, carried by its own root channel,
        // or excluded with a reason. A new runtime field fails here until it is classified.
        [Test]
        public void EveryRuntimeFieldIsSerializedCarriedOrJustified()
        {
            var assembly = typeof(SaveData).Assembly;
            var queue = new Queue<Type>();
            var seen = new HashSet<Type>();
            var used = new HashSet<(Type, string)>();
            var missing = new List<string>();
            void Reach(Type type)
            {
                if (type.IsArray) { Reach(type.GetElementType()); return; }
                if (type.IsGenericType) foreach (var argument in type.GetGenericArguments()) Reach(argument);
                if (type.Assembly == assembly && !type.IsEnum && !type.IsPrimitive) queue.Enqueue(type);
            }
            queue.Enqueue(typeof(SaveData));
            while (queue.Count > 0)
            {
                var type = queue.Dequeue();
                if (!seen.Add(type)) continue;
                foreach (var field in FineExactRuntime.Fields(type))
                {
                    var key = (field.DeclaringType, field.Name);
                    if (FineExactRuntime.Excluded.ContainsKey(key) || FineExactRuntime.Absent.ContainsKey(key)) { used.Add(key); continue; }
                    if (FineExactRuntime.Channels.ContainsKey(key)) { used.Add(key); Reach(field.FieldType); continue; }
                    if (FineExactRuntime.IsSerialized(field)) { Reach(field.FieldType); continue; }
                    missing.Add($"{field.DeclaringType.FullName}.{field.Name} : {field.FieldType}");
                }
            }
            TestContext.WriteLine($"runtime types reached: {seen.Count}");
            Assert.That(missing, Is.Empty, "Unclassified runtime fields:\n" + string.Join("\n", missing));
            var stale = FineExactRuntime.Excluded.Keys.Concat(FineExactRuntime.Channels.Keys).Concat(FineExactRuntime.Absent.Keys).Where(key => !used.Contains(key))
                .Select(key => key.Owner.FullName + "." + key.Field).ToArray();
            Assert.That(stale, Is.Empty, "Classification entries that name no reachable field");
            Assert.That(FineExactRuntime.Excluded.Values.Concat(FineExactRuntime.Channels.Values).Concat(FineExactRuntime.Absent.Values).All(reason => reason.Length > 20), Is.True);
        }
    }
}
#endif
