using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>
    /// Objects as text for a native save, for everything that is stored, compared or hashed. Unity supplies the members
    /// and their order. Every decimal number is taken from the object itself and written or read by <see cref="SaveNumber"/>,
    /// never by Unity.
    /// </summary>
    internal static class SaveJson
    {
        private const string Invalid = "save.json.invalid";
        private static readonly Dictionary<Type, bool> Decimals = new Dictionary<Type, bool>();
        private static readonly Dictionary<Type, Dictionary<string, FieldInfo>> Members = new Dictionary<Type, Dictionary<string, FieldInfo>>();

        internal static string Write(object value)
        {
            string text = JsonUtility.ToJson(value);
            if (value == null || !HasDecimals(value.GetType())) return text;
            var limits = SpatialSerializedInputLimits.Unbounded(exactNumbers: true);
            var node = Parse(ContractJson.Bytes(text), limits);
            TakeNumbers(node, value);
            var writer = new ContractJsonWriter(limits);
            DetachedCompleteSaveContract.WriteCanonicalNode(writer, node);
            return writer.FinishText();
        }

        internal static T Read<T>(string text)
        {
            var value = JsonUtility.FromJson<T>(text);
            if (value != null && HasDecimals(typeof(T)))
                GiveNumbers(Parse(ContractJson.Bytes(text), SpatialSerializedInputLimits.Unbounded(exactNumbers: true)), typeof(T), value);
            return value;
        }

        internal static T Read<T>(byte[] text) => Read<T>(new System.Text.UTF8Encoding(false, true).GetString(text));

        internal static T Copy<T>(T value) => Read<T>(Write(value));

        /// <summary>Replaces the text of every decimal number in Unity's text of an object by the object's own number.</summary>
        internal static void TakeNumbers(ContractJsonNode node, object value) => Take(node, value.GetType(), value);

        private static ContractJsonNode Parse(byte[] bytes, SpatialSerializedInputLimits limits) =>
            ContractJson.TryParse(bytes, limits, new SpatialIssueCollector(limits.MaximumDiagnostics), out var node)
                ? node : throw new InvalidDataException(Invalid);

        private static void Take(ContractJsonNode node, Type type, object value)
        {
            // Unity writes a missing object as an empty one. Its numbers are not the object's.
            if (value == null || !HasDecimals(type)) return;
            if (type == typeof(double) || type == typeof(float))
            {
                if (node.Kind != ContractJsonKind.Number) throw new InvalidDataException(Invalid);
                node.Text = SaveNumber.Write(type == typeof(float) ? (float)value : (double)value);
                return;
            }
            var element = Element(type);
            if (element != null)
            {
                var items = (IList)value;
                if (node.Kind != ContractJsonKind.Array || node.Items.Count != items.Count) throw new InvalidDataException(Invalid);
                for (int i = 0; i < items.Count; i++) Take(node.Items[i], element, items[i]);
                return;
            }
            if (node.Kind != ContractJsonKind.Object) throw new InvalidDataException(Invalid);
            var members = MembersOf(type);
            foreach (var field in node.Fields)
                if (members.TryGetValue(field.Key, out var member)) Take(field.Value, member.FieldType, member.GetValue(value));
        }

        // The object with its decimal numbers read from the text. A structure is a copy, so the caller stores it back.
        private static object GiveNumbers(ContractJsonNode node, Type type, object value)
        {
            if (node.Kind == ContractJsonKind.Null || !HasDecimals(type)) return value;
            if (type == typeof(double)) return SaveNumber.Read(node.Text);
            if (type == typeof(float)) return (float)SaveNumber.Read(node.Text);
            if (value == null) return null;
            var element = Element(type);
            if (element != null)
            {
                var items = (IList)value;
                if (node.Kind != ContractJsonKind.Array || node.Items.Count != items.Count) throw new InvalidDataException(Invalid);
                for (int i = 0; i < items.Count; i++) items[i] = GiveNumbers(node.Items[i], element, items[i]);
                return value;
            }
            if (node.Kind != ContractJsonKind.Object) throw new InvalidDataException(Invalid);
            var members = MembersOf(type);
            foreach (var field in node.Fields)
                if (members.TryGetValue(field.Key, out var member) && HasDecimals(member.FieldType))
                    member.SetValue(value, GiveNumbers(field.Value, member.FieldType, member.GetValue(value)));
            return value;
        }

        private static Type Element(Type type) => type.IsArray ? type.GetElementType() :
            type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>) ? type.GetGenericArguments()[0] : null;

        private static Dictionary<string, FieldInfo> MembersOf(Type type)
        {
            lock (Members)
            {
                if (Members.TryGetValue(type, out var known)) return known;
                // Unity writes no properties, so their hidden fields never match a member of the text.
                known = FineExactRuntime.Fields(type).Where(field => !field.IsNotSerialized && !field.IsInitOnly)
                    .GroupBy(field => field.Name).ToDictionary(group => group.Key, group => group.Last(), StringComparer.Ordinal);
                Members.Add(type, known);
                return known;
            }
        }

        // Whether a type can hold a decimal number, itself or in anything it holds.
        internal static bool HasDecimals(Type type)
        {
            lock (Decimals) return HasDecimals(type, new HashSet<Type>());
        }

        private static bool HasDecimals(Type type, HashSet<Type> open)
        {
            if (Decimals.TryGetValue(type, out bool known)) return known;
            if (type == typeof(double) || type == typeof(float)) return true;
            if (type.IsPrimitive || type.IsEnum || type == typeof(string)) return false;
            if (!open.Add(type)) return false; // Decided by the type that is still being looked at.
            var element = Element(type);
            bool found = element != null ? HasDecimals(element, open) :
                type.Assembly != typeof(object).Assembly && !typeof(UnityEngine.Object).IsAssignableFrom(type) &&
                MembersOf(type).Values.Any(field => HasDecimals(field.FieldType, open));
            // An answer "no" inside a circle of types is only final for the type that the question started with.
            if (found || open.Count == 1) Decimals[type] = found;
            open.Remove(type);
            return found;
        }
    }
}
