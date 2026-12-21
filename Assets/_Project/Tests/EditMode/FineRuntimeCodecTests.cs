#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Root format revision 3, step 2: the generated fine.codec.v1 runtime codec. Drift of the checked-in
    // generator outputs, exact round trips of a deterministic runtime that sets every encoded position,
    // strict reading at every payload truncation, and the capture rules (aliases, shared references,
    // exact types, absent members, enums, strings, bounds, canonical corridor content).
    public sealed class FineRuntimeCodecTests
    {
        // Pins the runtime and outcome encodings of the deterministic filler below (engine-version pin),
        // taken from passing campaign 455c3ecd on 5f80ea6f. The primitive bytes themselves are fixed by
        // FineCodecTests' independent golden frames.
        const string RuntimeGoldenSha256 = "630fe9ad07d7870e2b359a93c73bee3af436b4c34bdc3013422e4092b51e8ea7";
        const string OutcomeGoldenSha256 = "df7ad1cfd55513ced6d6b4b70487d0d5fa0b80082b91881a896ace704379af20";
        const string RuntimeKind = "fine.test.runtime";
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static FineCodecBounds Bounds()
        {
            var loaded = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath));
            Assert.That(loaded.IsSuccess, Is.True, loaded.Reason);
            return FineCodecBounds.From(loaded.Profile);
        }

        static string Normalize(string text) => text.Replace("\r\n", "\n");

        [Test]
        public void GeneratedOutputsMatchTheGenerator()
        {
            var outputs = FineCodecGenerator.Generate();
            var drift = new List<string>();
            foreach (var (path, expected) in new[] {
                (FineCodecGenerator.CodePath, outputs.Code), (FineCodecGenerator.SchemaPath, outputs.Schema),
                (FineCodecGenerator.LinkPath, outputs.Link) })
            {
                string actual = File.Exists(path) ? Normalize(File.ReadAllText(path)) : null;
                if (actual == expected) continue;
                drift.Add(path);
                TestContext.WriteLine("=== BEGIN " + path + " ===\n" + expected + "=== END " + path + " ===");
            }
            Assert.That(drift, Is.Empty, "Regenerate: copy each block printed above into its file.");
            Assert.That(FineRuntimeCodec.TypeCount, Is.EqualTo(outputs.Types.Length));
            Assert.That(FineRuntimeCodec.SchemaSha256, Is.EqualTo(FineCodec.Hex(FineCodec.Sha256(
                System.Text.Encoding.UTF8.GetBytes(Normalize(File.ReadAllText(FineCodecGenerator.SchemaPath)))))));
        }

        // ---- Deterministic filler: sets every encoded position, with nulls, empties and edge bits. ----

        static readonly double[] Doubles =
            { 1.0520000000001327, -0.0, double.Epsilon, BitConverter.Int64BitsToDouble(0x7FF8000000000123), 1e300, -2.5 };

        sealed class Filler
        {
            int n;
            internal object Value(Type type, int depth)
            {
                int k = ++n;
                if (type == typeof(bool)) return k % 2 == 1;
                if (type == typeof(int)) return k * 7 - 3;
                if (type == typeof(long)) return ((long)k << 33) | (uint)k;
                if (type == typeof(double)) return Doubles[k % Doubles.Length];
                if (type == typeof(string))
                    return k % 11 == 0 ? null : k % 13 == 0 ? "" : k % 17 == 0 ? "\u00e9\U0001F600" + k : "s" + k.ToString("D5");
                if (type.IsEnum) { var values = Enum.GetValues(type); return values.GetValue(k % values.Length); }
                if (depth > 2 && k % 9 == 0 && !type.IsValueType) return null;
                if (type.IsArray || type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
                {
                    if (depth > 2 && k % 10 == 0) return null;
                    Type element = type.IsArray ? type.GetElementType() : type.GetGenericArguments()[0];
                    int length = depth <= 2 ? 2 : k % 3;
                    var items = Enumerable.Range(0, length).Select(_ => Value(element, depth + 1)).ToArray();
                    if (type.IsArray) { var array = Array.CreateInstance(element, length); Array.Copy(items, array, length); return array; }
                    var list = (IList)Activator.CreateInstance(type);
                    foreach (var item in items) list.Add(item);
                    return list;
                }
                object value = Activator.CreateInstance(type);
                foreach (var field in FineExactRuntime.Fields(type))
                    if (FineCodecGenerator.IsEncoded(field)) field.SetValue(value, Value(field.FieldType, depth + 1));
                return value;
            }
        }

        internal static SaveData Runtime()
        {
            var runtime = (SaveData)new Filler().Value(typeof(SaveData), 0);
            runtime.livingDungeon = null; runtime.monsterContinuity = null;
            runtime.trapApparatus = null; runtime.timeProvenance = null;
            runtime.canonicalSpatialAuthority = runtime.validatedCanonicalSpatialState?.Authority;
            runtime.spatialFloors = runtime.validatedCanonicalSpatialState?.Floors;
            if (runtime.corridorContent != null)
                runtime.corridorContent = PhaseFiveSaveContracts.Canonicalize(new CorridorContentAuthority {
                    Assignments = (runtime.corridorContent.Assignments ?? new CorridorContentAssignment[0]).Where(a => a != null).ToArray() });
            return runtime;
        }

        static RunOutcomeRecord Outcome() => (RunOutcomeRecord)new Filler().Value(typeof(RunOutcomeRecord), 0);

        static byte[] Encode(SaveData runtime, FineCodecBounds bounds)
        {
            var writer = new FineCodecWriter();
            FineRuntimeCodec.Write(writer, bounds, runtime);
            return writer.Frame(RuntimeKind, 1);
        }

        static SaveData Decode(byte[] frame, FineCodecBounds bounds)
        {
            using (var reader = new FineCodecReader(FineCodecFrame.Read(frame, RuntimeKind, 1, 1 << 22, 0)))
            {
                var runtime = FineRuntimeCodec.Read(reader, bounds);
                reader.End();
                return runtime;
            }
        }

        static void Refused(Action action, string reason)
        {
            var error = Assert.Throws<FineCodecException>(() => action());
            Assert.That(error.Reason, Is.EqualTo(reason));
        }

        // Expedition rewards (P1 step 6): exact, nulls and order included, and strict on every truncation.
        [Test]
        public void RewardsRoundTripExactlyAndRefuseAnythingElse()
        {
            var bounds = Bounds();
            RunLootSummary Reward(string table, params string[] items) => new RunLootSummary {
                LootTableId = table, ResolverSeed = -7, ResolverSuccess = true, RollCount = 2, GeneratedItemIds = items,
                TotalGeneratedWorldValue = 31, TotalGeneratedReserveCost = 5, TotalGeneratedTradeableWorldValue = 30 };
            var live = new List<RunLootSummary> { Reward("loot.table.a", "loot.item.1", null, ""), Reward(null), Reward("", (string[])null) };
            byte[] payload = FineRuntimeCodec.Rewards(live, bounds);
            var restored = FineRuntimeCodec.ReadRewards(payload, bounds);
            Assert.That(FineExactRuntime.Difference(live, restored), Is.Null);
            CollectionAssert.AreEqual(payload, FineRuntimeCodec.Rewards(restored, FineCodecBounds.InProcess), "One encoding for storage and identity");
            Assert.That(FineRuntimeCodec.ReadRewards(FineRuntimeCodec.Rewards(new List<RunLootSummary>(), bounds), bounds), Is.Empty);

            CollectionAssert.AreNotEqual(FineRuntimeCodec.Rewards(new[] { Reward(null) }, bounds), FineRuntimeCodec.Rewards(new[] { Reward("") }, bounds),
                "A null and an empty string are different rewards");
            CollectionAssert.AreNotEqual(payload, FineRuntimeCodec.Rewards(new[] { live[1], live[0], live[2] }, bounds), "Collection order counts");
            for (int length = 0; length < payload.Length; length++)
                Assert.Throws<FineCodecException>(() => FineRuntimeCodec.ReadRewards(payload.Take(length).ToArray(), bounds), "Truncated at " + length);
            Refused(() => FineRuntimeCodec.ReadRewards(payload.Concat(new byte[] { 0 }).ToArray(), bounds), FineCodec.InvalidReason);
            Refused(() => FineRuntimeCodec.ReadRewards(new byte[] { 1, 0, 0, 0, 0 }, bounds), FineCodec.InvalidReason);
            Refused(() => FineRuntimeCodec.Rewards(new RunLootSummary[] { null }, bounds), FineCodec.InvalidReason);
            Refused(() => FineRuntimeCodec.Rewards(new[] { live[0], live[0] }, bounds), FineCodec.SharedReferenceReason);
            Refused(() => FineRuntimeCodec.Rewards(live, new FineCodecBounds(2, 1024)), FineCodec.InvalidReason);
        }

        [Test]
        public void RuntimeRoundTripIsExactAndReencodesIdentically()
        {
            var bounds = Bounds();
            var live = Runtime();
            byte[] frame = Encode(live, bounds);
            var restored = Decode(frame, bounds);
            Assert.That(FineExactRuntime.Difference(live, restored), Is.Null);
            Assert.That(ReferenceEquals(restored.canonicalSpatialAuthority, restored.validatedCanonicalSpatialState.Authority), Is.True);
            Assert.That(ReferenceEquals(restored.spatialFloors, restored.validatedCanonicalSpatialState.Floors), Is.True);
            Assert.That(Encode(restored, bounds), Is.EqualTo(frame));
            string sha = FineCodec.Hex(FineCodec.Sha256(frame));
            TestContext.WriteLine("runtime bytes=" + frame.Length + " sha256=" + sha);
            // Re-pinned after the conditional LatestOutcome alias (one flag byte) from the first passing run's log.
            // Previous pin: 5122 bytes, 857c5f9bafde96a1cd2daacdb99b4ed0929b91fafff0ef4c7a24559e36b64ca1.
            Assert.That(frame.Length, Is.EqualTo(5123));
            Assert.That(sha, Is.EqualTo(RuntimeGoldenSha256));
        }

        [Test]
        public void OutcomeRoundTripIsExactAndReencodesIdentically()
        {
            var bounds = Bounds();
            var live = Outcome();
            var writer = new FineCodecWriter();
            FineRuntimeCodec.WriteOutcome(writer, bounds, live);
            byte[] frame = writer.Frame("fine.test.outcome", 1);
            RunOutcomeRecord restored;
            using (var reader = new FineCodecReader(FineCodecFrame.Read(frame, "fine.test.outcome", 1, 1 << 20, 0)))
            { restored = FineRuntimeCodec.ReadOutcome(reader, bounds); reader.End(); }
            Assert.That(FineExactRuntime.Difference(live, restored), Is.Null);
            var again = new FineCodecWriter();
            FineRuntimeCodec.WriteOutcome(again, bounds, restored);
            Assert.That(again.Frame("fine.test.outcome", 1), Is.EqualTo(frame));
            string sha = FineCodec.Hex(FineCodec.Sha256(frame));
            TestContext.WriteLine("outcome bytes=" + frame.Length + " sha256=" + sha);
            Assert.That(frame.Length, Is.EqualTo(1664));
            Assert.That(sha, Is.EqualTo(OutcomeGoldenSha256));
        }

        [Test]
        public void EveryPayloadTruncationIsRefused()
        {
            var bounds = Bounds();
            var payload = FineCodecFrame.Read(Encode(Runtime(), bounds), RuntimeKind, 1, 1 << 22, 0).Payload;
            // Every offset of the first 8192 bytes, then a stride that keeps the run bounded, then the last 64.
            int stride = Math.Max(1, payload.Length / 4096);
            var lengths = Enumerable.Range(0, Math.Min(payload.Length, 8192))
                .Concat(Enumerable.Range(0, payload.Length / stride).Select(i => i * stride))
                .Concat(Enumerable.Range(Math.Max(0, payload.Length - 64), Math.Min(64, payload.Length)))
                .Where(length => length < payload.Length).Distinct();
            foreach (int length in lengths)
            {
                byte[] cut = FineCodecFrame.Write(RuntimeKind, 1, new FineRecordReference[0], payload.Take(length).ToArray());
                Assert.Throws<FineCodecException>(() => Decode(cut, bounds), "length " + length);
            }
        }

        [Test]
        public void ReaderBoundsAreEnforcedBeforeAllocation()
        {
            var bounds = Bounds();
            byte[] frame = Encode(Runtime(), bounds);
            Refused(() => Decode(frame, new FineCodecBounds(1, bounds.StringBytes)), FineCodec.InvalidReason);
            Refused(() => Decode(frame, new FineCodecBounds(bounds.ArrayElements, 5)), FineCodec.InvalidReason);
        }

        sealed class DerivedSaveData : SaveData { }

        static (object Owner, FieldInfo Field) First(object root, Func<FieldInfo, bool> wanted)
        {
            var queue = new Queue<object>(); queue.Enqueue(root);
            while (queue.Count > 0)
            {
                object current = queue.Dequeue();
                if (current is IList list) { foreach (var item in list) if (item != null) queue.Enqueue(item); continue; }
                foreach (var field in FineExactRuntime.Fields(current.GetType()))
                {
                    if (!FineCodecGenerator.IsEncoded(field)) continue;
                    if (wanted(field)) return (current, field);
                    object value = field.GetValue(current);
                    if (value != null && !(value is string) && !field.FieldType.IsPrimitive && !field.FieldType.IsEnum && !field.FieldType.IsValueType)
                        queue.Enqueue(value);
                }
            }
            throw new InvalidOperationException("No such field in the filled runtime.");
        }

        [Test]
        public void CaptureRefusesWhatTheCodecCannotRestoreExactly()
        {
            var bounds = Bounds();
            Action capture(SaveData runtime) => () => Encode(runtime, bounds);

            var shared = Runtime();
            var (owner, field) = First(shared, f => f.FieldType == typeof(string[]) && f.Name != nameof(SaveData.integrityFlags));
            // Non-empty: a shared zero-length array is allowed (deviation D-1).
            var flags = (string[])field.GetValue(owner);
            if (flags == null || flags.Length == 0) flags = new[] { "flag" };
            shared.integrityFlags = flags;
            field.SetValue(owner, flags);
            Refused(capture(shared), FineCodec.SharedReferenceReason);

            var alias = Runtime();
            alias.spatialFloors = alias.validatedCanonicalSpatialState.Floors.ToArray();
            Refused(capture(alias), FineCodec.SharedReferenceReason);
            var authority = Runtime();
            authority.canonicalSpatialAuthority = new CanonicalSpatialAuthorityMarker();
            Refused(capture(authority), FineCodec.SharedReferenceReason);

            var derived = new DerivedSaveData();
            Refused(capture(derived), FineCodec.TypeMismatchReason);

            var absent = Runtime();
            absent.livingDungeon = new LivingDungeonState();
            Refused(capture(absent), FineCodec.InvalidReason);

            var undefined = Runtime();
            var (enumOwner, enumField) = First(undefined, f => f.FieldType.IsEnum && !f.FieldType.IsDefined(typeof(FlagsAttribute), false));
            enumField.SetValue(enumOwner, Enum.ToObject(enumField.FieldType, 9999));
            Refused(capture(undefined), FineCodec.InvalidReason);

            var surrogate = Runtime();
            var (textOwner, textField) = First(surrogate, f => f.FieldType == typeof(string));
            textField.SetValue(textOwner, "a\uD800");
            Refused(capture(surrogate), FineCodec.InvalidStringReason);

            var longText = Runtime();
            textField = First(longText, f => f.FieldType == typeof(string)).Field;
            textField.SetValue(First(longText, f => f.FieldType == typeof(string)).Owner, new string('x', bounds.StringBytes + 1));
            Refused(capture(longText), FineCodec.InvalidReason);

            Refused(() => Encode(Runtime(), new FineCodecBounds(1, bounds.StringBytes)), FineCodec.InvalidReason);

            var corridor = Runtime();
            corridor.corridorContent = new CorridorContentAuthority { Assignments = new[] {
                new CorridorContentAssignment { FloorInstanceId = "floor.b", AssignmentId = "x" },
                new CorridorContentAssignment { FloorInstanceId = "floor.a", AssignmentId = "y" } } };
            Refused(capture(corridor), FineCodec.NoncanonicalReason);
        }

        [Test]
        public void ARefusedCaptureLeavesTheRuntimeUnchanged()
        {
            var bounds = Bounds();
            var runtime = Runtime();
            var twin = Runtime();
            runtime.livingDungeon = new LivingDungeonState(); twin.livingDungeon = runtime.livingDungeon;
            Assert.Throws<FineCodecException>(() => Encode(runtime, bounds));
            runtime.livingDungeon = null; twin.livingDungeon = null;
            Assert.That(FineExactRuntime.Difference(twin, runtime), Is.Null);
        }
    }
}
#endif
