#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Root format revision 3, implementation step 2: reflection inventory of the runtime graph the
    // generated codec must cover (Editor test only; the codec itself never uses reflection).
    public sealed class FineCodecInventoryTests
    {
        static string Access(FieldInfo f) => f.IsPublic ? "public" : f.IsAssembly ? "internal" : f.IsFamilyOrAssembly ? "protected-internal" :
            f.IsFamily ? "protected" : f.IsPrivate ? "private" : "other";

        static string Classify(FieldInfo f)
        {
            var key = (f.DeclaringType, f.Name);
            if (FineExactRuntime.Excluded.ContainsKey(key)) return "excluded";
            if (FineExactRuntime.Absent.ContainsKey(key)) return "absent";
            if (FineExactRuntime.Channels.ContainsKey(key)) return "channel";
            return FineExactRuntime.IsSerialized(f) ? "serialized" : "UNCLASSIFIED";
        }

        static string Name(Type t) => t.IsGenericType
            ? t.Name.Split('`')[0] + "<" + string.Join(",", t.GetGenericArguments().Select(Name)) + ">"
            : t.IsArray ? Name(t.GetElementType()) + "[]" : t.FullName ?? t.Name;

        [Test]
        public void ReportTheRuntimeGraphForTheCodecSchema()
        {
            var assembly = typeof(SaveData).Assembly;
            var queue = new Queue<Type>(); var seen = new HashSet<Type>(); var enums = new SortedSet<string>();
            void Reach(Type type)
            {
                if (type.IsArray) { Reach(type.GetElementType()); return; }
                if (type.IsGenericType) foreach (var a in type.GetGenericArguments()) Reach(a);
                if (type.IsEnum) { enums.Add(Name(type) + (type.IsDefined(typeof(FlagsAttribute), false) ? " [Flags]" : "") +
                    " underlying=" + Enum.GetUnderlyingType(type).Name + " values=" + string.Join(",",
                    Enum.GetValues(type).Cast<object>().Select(v => Convert.ToInt64(v)).OrderBy(v => v))); return; }
                if (type.Assembly == assembly && !type.IsPrimitive) queue.Enqueue(type);
            }
            queue.Enqueue(typeof(SaveData));
            var lines = new List<string>();
            while (queue.Count > 0)
            {
                var type = queue.Dequeue();
                if (!seen.Add(type)) continue;
                var ctor = type.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                lines.Add($"TYPE {Name(type)} value={type.IsValueType} sealed={type.IsSealed} abstract={type.IsAbstract} base={Name(type.BaseType ?? typeof(object))} " +
                    $"access={(type.IsPublic || type.IsNestedPublic ? "public" : "nonpublic")} ctor={(ctor == null ? "none" : ctor.IsPublic ? "public" : ctor.IsAssembly ? "internal" : "private")} " +
                    $"serializable={type.IsDefined(typeof(SerializableAttribute), false)}");
                foreach (var f in FineExactRuntime.Fields(type))
                {
                    string c = Classify(f);
                    lines.Add($"  FIELD {f.Name} : {Name(f.FieldType)} {Access(f)}{(f.IsInitOnly ? " readonly" : "")} {c}" +
                        (f.DeclaringType != type ? " declared-in=" + Name(f.DeclaringType) : ""));
                    if (c != "excluded" && c != "absent") Reach(f.FieldType);
                }
            }
            lines.Add("TYPES " + seen.Count);
            foreach (var e in enums) lines.Add("ENUM " + e);
            TestContext.WriteLine(string.Join("\n", lines));
            Assert.Pass("types: " + seen.Count);
        }
    }
}
#endif
