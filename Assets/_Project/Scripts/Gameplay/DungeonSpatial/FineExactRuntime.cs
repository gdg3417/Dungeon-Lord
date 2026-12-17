using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Native retention (2026-12-16). JsonUtility text is not an exact codec: it can move a double by one
    // unit in the last place, and it never writes a non-serialized member. Re-encoding with the same codec
    // cannot see either loss. The occupied root therefore carries the exact bits of every serialized
    // floating-point value beside the text, and it compares live and restored runtimes with a walk over
    // every instance field that does not depend on any codec.
    internal static class FineExactRuntime
    {
        internal const string Invalid = "fine.root.occupied_invalid";
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const int MaximumDepth = 64;

        private static string Backing(string property) => "<" + property + ">k__BackingField";

        // Non-serialized runtime members that the root carries through its own channel. The comparison
        // still requires each one equal.
        internal static readonly IReadOnlyDictionary<(Type Owner, string Field), string> Channels =
            new Dictionary<(Type, string), string>
            {
                [(typeof(SaveData), nameof(SaveData.validatedCanonicalSpatialState))] =
                    "Own text section of the runtime record; restored and re-bound with its aliases.",
                [(typeof(SaveData), nameof(SaveData.canonicalSpatialAuthority))] =
                    "Alias of validatedCanonicalSpatialState.Authority; RecordRuntime refuses a runtime where it is not.",
                [(typeof(SaveData), nameof(SaveData.spatialFloors))] =
                    "Alias of validatedCanonicalSpatialState.Floors; RecordRuntime refuses a runtime where it is not.",
                [(typeof(SaveData), nameof(SaveData.corridorContent))] = "Own text section, canonicalized on restore.",
                [(typeof(SaveData), nameof(SaveData.sharedBranchKnowledge))] = "Own text section of the runtime record.",
                [(typeof(SaveData), nameof(SaveData.sharedFloorKnowledge))] = "Own text section of the runtime record.",
            };

        // Non-serialized runtime members a coordinator runtime never holds. RecordRuntime refuses a runtime
        // where any is present, and the comparison requires both sides absent.
        internal static readonly IReadOnlyDictionary<(Type Owner, string Field), string> Absent =
            new Dictionary<(Type, string), string>
            {
                [(typeof(SaveData), nameof(SaveData.livingDungeon))] =
                    "The living dungeon belongs to the host save.",
                [(typeof(SaveData), nameof(SaveData.monsterContinuity))] =
                    "The coordinator's condition is the envelope's continuity section.",
                [(typeof(SaveData), nameof(SaveData.trapApparatus))] =
                    "The coordinator's apparatus is the envelope's apparatus section.",
                [(typeof(SaveData), nameof(SaveData.timeProvenance))] =
                    "Time provenance belongs to the host save, never to a coordinator.",
            };

        private const string TransientOutcome =
            "Transient run evidence. The save contract omits it, every coordinator fork (CopyRuntime) drops it, " +
            "and its only gameplay consumers (active mana credit, outcome consequences, floor learning and the " +
            "terminal receipt) read the expedition's own outcome inside the completing cut, before a root boundary. " +
            "Playback of a run completed before a root is the approved transitional limitation.";

        // Non-serialized runtime members the root does not carry, with the reason no later gameplay needs them.
        internal static readonly IReadOnlyDictionary<(Type Owner, string Field), string> Excluded =
            new Dictionary<(Type, string), string>
            {
                [(typeof(RunOutcomeRecord), Backing(nameof(RunOutcomeRecord.CombatEvents)))] = TransientOutcome,
                [(typeof(RunOutcomeRecord), Backing(nameof(RunOutcomeRecord.CombatMonsters)))] = TransientOutcome,
                [(typeof(RunOutcomeRecord), Backing(nameof(RunOutcomeRecord.CombatExecutable)))] = TransientOutcome,
                [(typeof(RunOutcomeRecord), Backing(nameof(RunOutcomeRecord.CombatWork)))] = TransientOutcome,
                [(typeof(RunOutcomeRecord), Backing(nameof(RunOutcomeRecord.ActiveMana)))] = TransientOutcome,
                [(typeof(RunOutcomeRecord), Backing(nameof(RunOutcomeRecord.Party)))] = TransientOutcome,
                [(typeof(RunOutcomeRecord), Backing(nameof(RunOutcomeRecord.EncounterEvents)))] = TransientOutcome,
                [(typeof(RunOutcomeRecord), Backing(nameof(RunOutcomeRecord.BranchOutcomes)))] = TransientOutcome,
                [(typeof(RunOutcomeRecord), Backing(nameof(RunOutcomeRecord.FloorTransitions)))] = TransientOutcome,
                [(typeof(RunOutcomeRecord), Backing(nameof(RunOutcomeRecord.DepthObjective)))] = TransientOutcome,
                [(typeof(RunOutcomeRecord), Backing(nameof(RunOutcomeRecord.SpatialEvents)))] = TransientOutcome,
                [(typeof(RunOutcomeRecord), Backing(nameof(RunOutcomeRecord.PresentationSteps)))] = TransientOutcome,
                [(typeof(RunOutcomeRecord), Backing(nameof(RunOutcomeRecord.PresentationLayoutFingerprint)))] = TransientOutcome,
                [(typeof(RunOutcomeRecord), Backing(nameof(RunOutcomeRecord.PresentationCorridorFingerprint)))] = TransientOutcome,
            };

        private static readonly Dictionary<Type, FieldInfo[]> AllFields = new Dictionary<Type, FieldInfo[]>();
        private static readonly Dictionary<Type, FieldInfo[]> SerializedFields = new Dictionary<Type, FieldInfo[]>();

        // Every instance field, base type first, then declaration order (metadata token).
        internal static FieldInfo[] Fields(Type type)
        {
            lock (AllFields)
            {
                if (AllFields.TryGetValue(type, out var known)) return known;
                var chain = new List<Type>();
                for (var t = type; t != null && t != typeof(object) && t != typeof(ValueType); t = t.BaseType) chain.Insert(0, t);
                var fields = chain.SelectMany(t => t.GetFields(Instance | BindingFlags.DeclaredOnly).OrderBy(f => f.MetadataToken)).ToArray();
                AllFields.Add(type, fields);
                return fields;
            }
        }

        // The fields JsonUtility writes: public or [SerializeField], not static, readonly or [NonSerialized],
        // of a type the Unity serializer supports.
        internal static bool IsSerialized(FieldInfo field) =>
            !field.IsStatic && !field.IsInitOnly && !field.IsLiteral && !field.IsNotSerialized &&
            (field.IsPublic || field.IsDefined(typeof(SerializeField), false)) && IsSerializedType(field.FieldType);

        internal static bool IsSerializedType(Type type)
        {
            if (type.IsPrimitive || type.IsEnum || type == typeof(string)) return true;
            if (type.IsArray) return type.GetArrayRank() == 1 && IsElement(type.GetElementType());
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)) return IsElement(type.GetGenericArguments()[0]);
            if (typeof(UnityEngine.Object).IsAssignableFrom(type)) return true;
            if (type.IsAbstract || type.IsInterface || type.Assembly == typeof(object).Assembly) return false;
            if (type.IsValueType && type.Namespace != null && type.Namespace.StartsWith("UnityEngine", StringComparison.Ordinal)) return true;
            return type.IsDefined(typeof(SerializableAttribute), false);
        }

        private static bool IsElement(Type element) =>
            !element.IsArray && !(element.IsGenericType && element.GetGenericTypeDefinition() == typeof(List<>)) && IsSerializedType(element);

        private static FieldInfo[] Serialized(Type type)
        {
            lock (SerializedFields)
            {
                if (SerializedFields.TryGetValue(type, out var known)) return known;
                var fields = Fields(type).Where(IsSerialized).ToArray();
                SerializedFields.Add(type, fields);
                return fields;
            }
        }

        // ---- Exact values: floating-point bits and nulls ----------------------------------------

        // JsonUtility text loses two things a live runtime holds: the last bit of some doubles, and every
        // null string, array, list or class member below the top level (it writes "" or an empty value and
        // reads back a non-null one). The exact table carries the bits of every serialized floating-point
        // value and one flag for every serialized reference position that is null in the live runtime.
        internal sealed class Table
        {
            internal readonly long[] Floats;
            internal readonly bool[] Nulls;
            internal Table(long[] floats, bool[] nulls)
            {
                Floats = floats ?? throw new InvalidDataException(Invalid);
                Nulls = nulls ?? throw new InvalidDataException(Invalid);
            }
        }

        // The exact table of `decoded` (a fresh decode of the text), taken from `live` along the decoded shape,
        // which the same text always reproduces, so collection and application align exactly.
        internal static Table Collect(IEnumerable<(object Decoded, object Live)> roots)
        {
            var cursor = new Cursor(null);
            foreach (var root in roots) if (root.Decoded != null) cursor.Visit(root.Decoded, root.Live, root.Live != null, root.Decoded.GetType(), 0);
            return new Table(cursor.Floats.ToArray(), cursor.Nulls.ToArray());
        }

        internal static void Apply(IEnumerable<object> roots, Table table)
        {
            var cursor = new Cursor(table ?? throw new InvalidDataException(Invalid));
            foreach (var root in roots) if (root != null) cursor.Visit(root, null, false, root.GetType(), 0);
            if (cursor.NextFloat != table.Floats.Length || cursor.NextNull != table.Nulls.Length) throw new InvalidDataException(Invalid);
        }

        // Makes a codec copy exact: `decoded` becomes field-for-field equal to `live` (bits and nulls).
        internal static void Exact(IEnumerable<(object Decoded, object Live)> roots)
        {
            var pairs = roots.ToArray();
            Apply(pairs.Select(pair => pair.Decoded), Collect(pairs));
        }

        internal static void Write(BinaryWriter writer, Table table)
        {
            writer.Write(table.Floats.Length);
            foreach (long value in table.Floats) writer.Write(value);
            writer.Write(table.Nulls.Length);
            var packed = new byte[(table.Nulls.Length + 7) / 8];
            for (int i = 0; i < table.Nulls.Length; i++) if (table.Nulls[i]) packed[i >> 3] |= (byte)(1 << (i & 7));
            writer.Write(packed);
        }

        internal static Table Read(BinaryReader reader, int maximumBytes)
        {
            int count = reader.ReadInt32();
            if (count < 0 || count > maximumBytes / sizeof(long)) throw new InvalidDataException(Invalid);
            var floats = new long[count];
            for (int i = 0; i < count; i++) floats[i] = reader.ReadInt64();
            int flags = reader.ReadInt32();
            if (flags < 0 || flags > maximumBytes * 8L) throw new InvalidDataException(Invalid);
            byte[] packed = reader.ReadBytes((flags + 7) / 8);
            if (packed.Length != (flags + 7) / 8) throw new EndOfStreamException();
            // Padding bits must be clear, so one table has one encoding.
            if (flags % 8 != 0 && (packed[packed.Length - 1] >> (flags % 8)) != 0) throw new InvalidDataException(Invalid);
            var nulls = new bool[flags];
            for (int i = 0; i < flags; i++) nulls[i] = (packed[i >> 3] & (1 << (i & 7))) != 0;
            return new Table(floats, nulls);
        }

        private static bool IsReference(Type type) =>
            type == typeof(string) || type.IsArray || !type.IsValueType && !typeof(UnityEngine.Object).IsAssignableFrom(type);

        private sealed class Cursor
        {
            private readonly Table apply;
            internal readonly List<long> Floats = new List<long>();
            internal readonly List<bool> Nulls = new List<bool>();
            internal int NextFloat, NextNull;

            internal Cursor(Table apply) { this.apply = apply; }

            private long TakeFloat()
            {
                if (NextFloat >= apply.Floats.Length) throw new InvalidDataException(Invalid);
                return apply.Floats[NextFloat++];
            }

            private bool TakeNull()
            {
                if (NextNull >= apply.Nulls.Length) throw new InvalidDataException(Invalid);
                return apply.Nulls[NextNull++];
            }

            // Returns the value to store back: value types are copied, and a reference position the live
            // runtime holds as null is restored to null.
            internal object Visit(object decoded, object live, bool liveKnown, Type type, int depth)
            {
                if (depth > MaximumDepth) throw new InvalidDataException(Invalid);
                if (type == typeof(double))
                {
                    if (apply != null) return BitConverter.Int64BitsToDouble(TakeFloat());
                    Floats.Add(BitConverter.DoubleToInt64Bits(live is double exact ? exact : (double)decoded));
                    return decoded;
                }
                if (type == typeof(float))
                {
                    if (apply != null) return BitConverter.Int32BitsToSingle(unchecked((int)TakeFloat()));
                    Floats.Add(BitConverter.SingleToInt32Bits(live is float exact ? exact : (float)decoded));
                    return decoded;
                }
                if (decoded == null || type.IsPrimitive || type.IsEnum || typeof(UnityEngine.Object).IsAssignableFrom(type)) return decoded;
                // Below the top level, every serialized reference position carries a null flag. The roots
                // themselves are present or absent through their own record sections.
                if (depth > 0 && IsReference(type))
                {
                    // Collection never changes the decoded shape; application then walks the same shape.
                    if (apply == null)
                    {
                        bool liveNull = liveKnown && live == null;
                        Nulls.Add(liveNull);
                        if (liveNull) return decoded;
                    }
                    else if (TakeNull()) return null;
                }
                if (type == typeof(string)) return decoded;
                if (decoded is IList list && (type.IsArray || type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)))
                {
                    var element = type.IsArray ? type.GetElementType() : type.GetGenericArguments()[0];
                    var other = live as IList;
                    bool aligned = other != null && other.Count == list.Count;
                    for (int i = 0; i < list.Count; i++)
                    {
                        var value = Visit(list[i], aligned ? other[i] : null, aligned, element, depth + 1);
                        if (!ReferenceEquals(value, list[i]) || element.IsValueType) list[i] = value;
                    }
                    return decoded;
                }
                if (depth > 0 && !IsSerializedType(type)) return decoded;
                bool same = live != null && live.GetType() == decoded.GetType();
                foreach (var field in Serialized(type))
                {
                    var current = field.GetValue(decoded);
                    var value = Visit(current, same ? field.GetValue(live) : null, same, field.FieldType, depth + 1);
                    if (field.FieldType.IsValueType || !ReferenceEquals(value, current)) field.SetValue(decoded, value);
                }
                return decoded;
            }
        }

        // ---- Codec-independent comparison -------------------------------------------------------

        // The first path at which two runtimes differ, or null. Every instance field of every reachable
        // object is compared, floating point by its bits, except the justified exclusions above.
        // Exception data key carrying the first differing field path (developer diagnostic, not a reason code).
        internal const string DifferenceKey = "fine.root.exact_difference";

        internal static string Difference(object expected, object actual) =>
            Compare(expected, actual, "runtime", 0, new HashSet<(object, object)>(PairComparer.Instance));

        private sealed class PairComparer : IEqualityComparer<(object, object)>
        {
            internal static readonly PairComparer Instance = new PairComparer();
            public bool Equals((object, object) x, (object, object) y) => ReferenceEquals(x.Item1, y.Item1) && ReferenceEquals(x.Item2, y.Item2);
            public int GetHashCode((object, object) value) =>
                RuntimeHelpers.GetHashCode(value.Item1) * 31 + RuntimeHelpers.GetHashCode(value.Item2);
        }

        private static string Compare(object a, object b, string path, int depth, HashSet<(object, object)> seen)
        {
            if (a == null || b == null) return a == null && b == null ? null : path + " (null)";
            var type = a.GetType();
            if (type != b.GetType()) return path + " (type)";
            if (depth > MaximumDepth) return path + " (depth)";
            if (type == typeof(double))
                return BitConverter.DoubleToInt64Bits((double)a) == BitConverter.DoubleToInt64Bits((double)b) ? null : path;
            if (type == typeof(float))
                return BitConverter.SingleToInt32Bits((float)a) == BitConverter.SingleToInt32Bits((float)b) ? null : path;
            if (type == typeof(decimal))
                return decimal.GetBits((decimal)a).SequenceEqual(decimal.GetBits((decimal)b)) ? null : path;
            if (type.IsPrimitive || type.IsEnum || type == typeof(string)) return a.Equals(b) ? null : path;
            if (a is UnityEngine.Object || a is Delegate || a is MemberInfo)
                return ReferenceEquals(a, b) ? null : path + " (reference)";
            if (!type.IsValueType && !seen.Add((a, b))) return null;
            if (a is IDictionary first)
            {
                var second = (IDictionary)b;
                if (first.Count != second.Count) return path + " (count)";
                foreach (var key in Ordered(first.Keys.Cast<object>()))
                {
                    if (!second.Contains(key)) return path + "[" + key + "] (missing)";
                    var found = Compare(first[key], second[key], path + "[" + key + "]", depth + 1, seen);
                    if (found != null) return found;
                }
                return null;
            }
            if (a is IList left)
            {
                var right = (IList)b;
                if (left.Count != right.Count) return path + " (count)";
                for (int i = 0; i < left.Count; i++)
                {
                    var found = Compare(left[i], right[i], path + "[" + i + "]", depth + 1, seen);
                    if (found != null) return found;
                }
                return null;
            }
            if (a is IEnumerable sequence)
            {
                var x = Ordered(sequence.Cast<object>()).ToArray();
                var y = Ordered(((IEnumerable)b).Cast<object>()).ToArray();
                if (x.Length != y.Length) return path + " (count)";
                for (int i = 0; i < x.Length; i++)
                {
                    var found = Compare(x[i], y[i], path + "{" + i + "}", depth + 1, seen);
                    if (found != null) return found;
                }
                return null;
            }
            foreach (var field in Fields(type))
            {
                if (Excluded.ContainsKey((field.DeclaringType, field.Name))) continue;
                var found = Compare(field.GetValue(a), field.GetValue(b), path + "." + field.Name, depth + 1, seen);
                if (found != null) return found;
            }
            return null;
        }

        // Unordered collections compare in a canonical order: ordinal for strings, natural otherwise.
        private static IEnumerable<object> Ordered(IEnumerable<object> items)
        {
            var all = items.ToArray();
            if (all.Length < 2) return all;
            if (all.All(item => item is string)) return all.OrderBy(item => (string)item, StringComparer.Ordinal);
            if (all.All(item => item is IComparable) && all.Select(item => item.GetType()).Distinct().Count() == 1)
                return all.OrderBy(item => item, Comparer<object>.Default);
            return all;
        }
    }
}
