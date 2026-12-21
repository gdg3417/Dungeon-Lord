#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Root format revision 3, step 2: the Editor generator of fine.codec.v1's runtime codec. It walks the
    // runtime type graph from SaveData (fields base first, then declaration order) and applies the schema
    // declarations below. Its three outputs are checked in; FineRuntimeCodecTests regenerates them and
    // refuses any drift. Generation fails on any position the schema does not decide.
    internal static class FineCodecGenerator
    {
        internal const string CodePath = "Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineRuntimeCodec.Generated.cs";
        internal const string SchemaPath = "Assets/_Project/Data/Production/Save/fine_codec_schema_v1.json";
        internal const string LinkPath = "Assets/_Project/link.xml";

        internal const string ArrayBound = "save.raw.array";
        internal const string StringBound = "save.raw.string";

        internal sealed class Outputs
        {
            internal string Code, Schema, Link;
            internal Type[] Types;
        }

        // Rule 1: the only two aliases, each a member of a field of the same owner.
        private static readonly Dictionary<(Type, string), (string Holder, string Member)> Aliases =
            new Dictionary<(Type, string), (string, string)>
            {
                [(typeof(SaveData), nameof(SaveData.canonicalSpatialAuthority))] =
                    (nameof(SaveData.validatedCanonicalSpatialState), nameof(DetachedCanonicalSpatialSaveState.Authority)),
                [(typeof(SaveData), nameof(SaveData.spatialFloors))] =
                    (nameof(SaveData.validatedCanonicalSpatialState), nameof(DetachedCanonicalSpatialSaveState.Floors)),
            };

        // Rule 1 addition (owner-approved, 2026-12-19): a conditional alias of the last element of an array field
        // of the same owner, written as a flag and, when it is not that same object, in full.
        private static readonly Dictionary<(Type, string), string> LastAliases = new Dictionary<(Type, string), string>
        {
            [(typeof(RunHistoryState), nameof(RunHistoryState.LatestOutcome))] = nameof(RunHistoryState.RecentOutcomes),
        };

        // Rule 2: capture checks the schema names, by type.
        private static readonly Dictionary<Type, string> CaptureChecks = new Dictionary<Type, string>
        {
            [typeof(CorridorContentAuthority)] = "CheckCanonicalCorridor",
        };

        // Rule 5: the source of every string position, by field name. Every source is an ASCII identifier
        // or key that content, configuration or code produces; none is player text. Capture refuses a
        // lone surrogate whatever the source.
        private static readonly (string Suffix, string Source)[] StringSources =
        {
            ("Keys", "localization-key"), ("Key", "localization-key"),
            ("Fingerprint", "generated-fingerprint"),
            ("InstanceId", "generated-identifier"), ("AssignmentId", "generated-identifier"),
            ("TransactionId", "generated-identifier"), ("RunId", "generated-identifier"),
            ("EdgeId", "generated-identifier"), ("NodeId", "generated-identifier"), ("FloorId", "generated-identifier"),
            ("ItemIds", "generated-identifier"),
            ("DefinitionId", "content-id"), ("OptionId", "content-id"), ("OptionIds", "content-id"),
            ("CategoryId", "content-id"), ("ProjectId", "content-id"), ("ProjectIds", "content-id"),
            ("ObjectiveId", "content-id"), ("ObjectiveIds", "content-id"), ("RuleSourceId", "content-id"),
            ("RuleSourceIdUsed", "content-id"), ("LootTableId", "content-id"), ("LootId", "content-id"),
            ("BandId", "content-id"), ("BandIdUsed", "content-id"), ("PostureId", "content-id"),
            ("PointId", "content-id"), ("BranchId", "content-id"), ("SlotId", "content-id"),
            ("StructureId", "content-id"), ("TierBefore", "content-id"), ("TierAfter", "content-id"),
        };

        private static readonly Dictionary<(Type, string), string> StringSourceOverrides = new Dictionary<(Type, string), string>
        {
            [(typeof(SaveData), nameof(SaveData.contentVersion))] = "content-version",
            [(typeof(SaveData), nameof(SaveData.lastKnownAppState))] = "generated-identifier",
            [(typeof(SaveData), nameof(SaveData.integrityFlags))] = "generated-identifier",
        };

        private static string StringSource(FieldInfo field)
        {
            if (StringSourceOverrides.TryGetValue((field.DeclaringType, field.Name), out string source)) return source;
            foreach (var (suffix, value) in StringSources)
                if (field.Name.EndsWith(suffix, StringComparison.Ordinal)) return value;
            throw new InvalidOperationException("No string source for " + field.DeclaringType.FullName + "." + field.Name);
        }

        private enum Role { Encoded, Alias, LastAlias, Absent, Excluded }

        // For the tests' deterministic filler: the positions the codec writes.
        internal static bool IsEncoded(FieldInfo field) => RoleOf(field) == Role.Encoded || RoleOf(field) == Role.LastAlias;

        private static Role RoleOf(FieldInfo field)
        {
            var key = (field.DeclaringType, field.Name);
            if (Aliases.ContainsKey(key)) return Role.Alias;
            if (LastAliases.ContainsKey(key)) return Role.LastAlias;
            if (FineExactRuntime.Absent.ContainsKey(key)) return Role.Absent;
            if (FineExactRuntime.Excluded.ContainsKey(key)) return Role.Excluded;
            if (FineExactRuntime.Channels.ContainsKey(key) || FineExactRuntime.IsSerialized(field)) return Role.Encoded;
            throw new InvalidOperationException("Field neither encoded nor declared: " + field.DeclaringType.FullName + "." + field.Name);
        }

        private static bool IsList(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>);
        private static Type Element(Type type) => type.IsArray ? type.GetElementType() : type.GetGenericArguments()[0];
        private static bool IsCollection(Type type) => type.IsArray || IsList(type);

        private static string CsName(Type type)
        {
            if (type == typeof(bool)) return "bool";
            if (type == typeof(int)) return "int";
            if (type == typeof(long)) return "long";
            if (type == typeof(double)) return "double";
            if (type == typeof(string)) return "string";
            if (type.IsArray) return CsName(type.GetElementType()) + "[]";
            if (IsList(type)) return "global::System.Collections.Generic.List<" + CsName(Element(type)) + ">";
            return "global::" + type.FullName.Replace('+', '.');
        }

        private static string Short(Type type) => type.FullName.Replace("DungeonBuilder.M0.", "").Replace('.', '_').Replace('+', '_');

        private static string Token(Type type)
        {
            if (type == typeof(bool)) return "bool";
            if (type == typeof(int)) return "i32";
            if (type == typeof(long)) return "i64";
            if (type == typeof(double)) return "f64";
            if (type == typeof(string)) return "string";
            if (type.IsEnum) return "enum:" + type.FullName;
            if (type.IsArray) return "array:" + Token(type.GetElementType());
            if (IsList(type)) return "list:" + Token(Element(type));
            return (type.IsValueType ? "struct:" : "object:") + type.FullName;
        }

        private static void Check(Type type, Assembly assembly)
        {
            if (type.IsPrimitive && type != typeof(bool) && type != typeof(int) && type != typeof(long) && type != typeof(double))
                throw new InvalidOperationException("Primitive without an encoding: " + type);
            if (type.IsEnum && Enum.GetUnderlyingType(type) != typeof(int))
                throw new InvalidOperationException("Enum underlying type must be Int32: " + type);
            if (IsCollection(type) && (type.IsArray && type.GetArrayRank() != 1 || IsCollection(Element(type))))
                throw new InvalidOperationException("Nested or multi-dimensional collection: " + type);
            if (!type.IsPrimitive && !type.IsEnum && type != typeof(string) && !IsCollection(type))
            {
                if (type.Assembly != assembly) throw new InvalidOperationException("Foreign type in the runtime graph: " + type);
                // Rule 3: no polymorphic positions.
                if (!type.IsValueType && (!type.IsSealed || type.IsAbstract) && type != typeof(SaveData))
                    throw new InvalidOperationException("Polymorphic position: " + type);
            }
        }

        internal static Outputs Generate()
        {
            var assembly = typeof(SaveData).Assembly;
            var order = new List<Type>();
            var enums = new List<Type>();
            var queue = new Queue<Type>();
            queue.Enqueue(typeof(SaveData));
            void Reach(Type type)
            {
                Check(type, assembly);
                if (IsCollection(type)) { Reach(Element(type)); return; }
                if (type.IsEnum) { if (!enums.Contains(type)) enums.Add(type); return; }
                if (!type.IsPrimitive && type != typeof(string)) queue.Enqueue(type);
            }
            while (queue.Count > 0)
            {
                var type = queue.Dequeue();
                if (order.Contains(type)) continue;
                order.Add(type);
                foreach (var field in FineExactRuntime.Fields(type))
                    if (RoleOf(field) == Role.Encoded || RoleOf(field) == Role.LastAlias) Reach(field.FieldType);
            }

            var code = new StringBuilder();
            var schema = new StringBuilder();
            void C(string line) => code.Append(line).Append('\n');
            void S(string line) => schema.Append(line).Append('\n');

            S("{\"Schema\":\"fine_codec_schema\",\"SchemaVersion\":1,\"Codec\":\"fine.codec.v1\",\"Root\":\"DungeonBuilder.M0.SaveData\",");
            S("\"Bounds\":{\"" + ArrayBound + "\":\"SaveSpatialMigrationLimitsProfile.Raw.MaximumArrayElements\",\"" +
              StringBound + "\":\"SaveSpatialMigrationLimitsProfile.Raw.MaximumStringBytes\"},");
            S("\"Types\":[");

            var body = new StringBuilder();
            void B(string line) => body.Append(line).Append('\n');
            int local = 0;

            string EnumTable(Type type) => "E_" + Short(type);
            int MinBytes(Type type)
            {
                if (type == typeof(bool)) return 1;
                if (type == typeof(int) || type.IsEnum) return 4;
                if (type == typeof(long) || type == typeof(double)) return 8;
                if (type.IsValueType)
                    return FineExactRuntime.Fields(type).Where(f => RoleOf(f) == Role.Encoded).Sum(f => MinBytes(f.FieldType));
                return 1;
            }

            // Statements writing `value` of `type`.
            void Write(string indent, Type type, string value)
            {
                if (type == typeof(bool)) B(indent + "w.Bool(" + value + ");");
                else if (type == typeof(int)) B(indent + "w.I32(" + value + ");");
                else if (type == typeof(long)) B(indent + "w.I64(" + value + ");");
                else if (type == typeof(double)) B(indent + "w.Double(" + value + ");");
                else if (type == typeof(string)) B(indent + "w.String(" + value + ", c.StringBytes);");
                else if (type.IsEnum)
                    B(indent + (type.IsDefined(typeof(FlagsAttribute), false)
                        ? "w.Flags((int)" + value + ", " + EnumTable(type) + "Mask);"
                        : "w.Enum((int)" + value + ", " + EnumTable(type) + ");"));
                else if (IsCollection(type))
                {
                    string a = "a" + local++, e = "e" + local++;
                    B(indent + "{");
                    B(indent + "    var " + a + " = " + value + ";");
                    B(indent + "    if (c.Enter(w, " + a + ", typeof(" + CsName(type) + ")))");
                    B(indent + "    {");
                    B(indent + "        w.Count(" + a + "." + (type.IsArray ? "Length" : "Count") + ", c.ArrayElements);");
                    B(indent + "        foreach (var " + e + " in " + a + ")");
                    B(indent + "        {");
                    Write(indent + "            ", Element(type), e);
                    B(indent + "        }");
                    B(indent + "    }");
                    B(indent + "}");
                }
                else B(indent + "W_" + Short(type) + "(w, c, " + value + ");");
            }

            // An expression, or statements assigning `target`, reading `type`.
            void Read(string indent, Type type, string target)
            {
                if (type == typeof(bool)) B(indent + target + " = r.Bool();");
                else if (type == typeof(int)) B(indent + target + " = r.I32();");
                else if (type == typeof(long)) B(indent + target + " = r.I64();");
                else if (type == typeof(double)) B(indent + target + " = r.Double();");
                else if (type == typeof(string)) B(indent + target + " = r.String(b.StringBytes);");
                else if (type.IsEnum)
                    B(indent + target + " = (" + CsName(type) + ")" + (type.IsDefined(typeof(FlagsAttribute), false)
                        ? "r.Flags(" + EnumTable(type) + "Mask);" : "r.Enum(" + EnumTable(type) + ");"));
                else if (IsCollection(type))
                {
                    string n = "n" + local++, a = "a" + local++, i = "i" + local++;
                    Type element = Element(type);
                    B(indent + "if (r.Presence())");
                    B(indent + "{");
                    B(indent + "    int " + n + " = r.Count(b.ArrayElements, " + MinBytes(element) + ");");
                    if (type.IsArray)
                    {
                        B(indent + "    var " + a + " = FineCodecCapture.NewArray<" + CsName(element) + ">(" + n + ");");
                        B(indent + "    for (int " + i + " = 0; " + i + " < " + n + "; " + i + "++)");
                        B(indent + "    {");
                        Read(indent + "        ", element, a + "[" + i + "]");
                        B(indent + "    }");
                    }
                    else
                    {
                        string item = "v" + local++;
                        B(indent + "    var " + a + " = new " + CsName(type) + "(" + n + ");");
                        B(indent + "    for (int " + i + " = 0; " + i + " < " + n + "; " + i + "++)");
                        B(indent + "    {");
                        B(indent + "        " + CsName(element) + " " + item + ";");
                        Read(indent + "        ", element, item);
                        B(indent + "        " + a + ".Add(" + item + ");");
                        B(indent + "    }");
                    }
                    B(indent + "    " + target + " = " + a + ";");
                    B(indent + "}");
                    B(indent + "else " + target + " = null;");
                }
                else B(indent + target + " = R_" + Short(type) + "(r, b);");
            }

            string Access(FieldInfo field)
            {
                if (field.IsPublic || field.IsAssembly || field.IsFamilyOrAssembly) return field.Name;
                string accessor = "Codec" + char.ToUpperInvariant(field.Name[0]) + field.Name.Substring(1);
                var property = field.DeclaringType.GetProperty(accessor, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (property == null || property.PropertyType != field.FieldType || !property.CanRead || !property.CanWrite)
                    throw new InvalidOperationException("Private field without a codec accessor: " + field.DeclaringType.FullName + "." + field.Name);
                return accessor;
            }

            for (int t = 0; t < order.Count; t++)
            {
                Type type = order[t];
                string name = Short(type), cs = CsName(type);
                var fields = FineExactRuntime.Fields(type);
                S("{\"Type\":\"" + type.FullName + "\",\"Kind\":\"" + (type.IsValueType ? "struct" : "class") + "\"" +
                  (CaptureChecks.TryGetValue(type, out string checkName) ? ",\"CaptureCheck\":\"" + checkName + "\"" : "") + ",\"Fields\":[");
                for (int f = 0; f < fields.Length; f++)
                {
                    FieldInfo field = fields[f];
                    Role role = RoleOf(field);
                    var entry = new StringBuilder("{\"Name\":\"" + field.Name + "\"");
                    if (role == Role.Alias)
                    {
                        var alias = Aliases[(field.DeclaringType, field.Name)];
                        entry.Append(",\"Encoding\":\"alias\",\"Target\":\"" + alias.Holder + "." + alias.Member + "\"");
                    }
                    else if (role == Role.LastAlias)
                        entry.Append(",\"Encoding\":\"alias-of-last-or-" + Token(field.FieldType) + "\",\"Target\":\"" +
                            LastAliases[(field.DeclaringType, field.Name)] + "\"");
                    else if (role == Role.Absent) entry.Append(",\"Encoding\":\"absent\"");
                    else if (role == Role.Excluded) entry.Append(",\"Encoding\":\"excluded\"");
                    else
                    {
                        entry.Append(",\"Encoding\":\"" + Token(field.FieldType) + "\"");
                        if (IsCollection(field.FieldType)) entry.Append(",\"Bound\":\"" + ArrayBound + "\"");
                        Type leaf = IsCollection(field.FieldType) ? Element(field.FieldType) : field.FieldType;
                        if (leaf == typeof(string)) entry.Append(",\"StringBound\":\"" + StringBound + "\",\"Source\":\"" + StringSource(field) + "\"");
                        string access = Access(field);
                        if (access != field.Name) entry.Append(",\"Accessor\":\"" + access + "\"");
                    }
                    entry.Append("}");
                    S(entry + (f + 1 < fields.Length ? "," : ""));
                }
                S("]}" + (t + 1 < order.Count ? "," : ""));

                // Writer.
                B("        internal static void W_" + name + "(FineCodecWriter w, FineCodecCapture c, " + cs + " v)");
                B("        {");
                if (!type.IsValueType)
                {
                    B("            if (!c.Enter(w, v, typeof(" + cs + "))) return;");
                    if (checkName != null) B("            " + checkName + "(v);");
                }
                foreach (var field in fields)
                {
                    Role role = RoleOf(field);
                    if (role == Role.Alias)
                    {
                        var alias = Aliases[(field.DeclaringType, field.Name)];
                        B("            FineCodecCapture.Alias(v." + field.Name + ", v." + alias.Holder + "?." + alias.Member + ");");
                    }
                    else if (role == Role.LastAlias)
                    {
                        B("            if (!FineCodecCapture.WriteLastAlias(w, v." + field.Name + ", v." + LastAliases[(field.DeclaringType, field.Name)] + "))");
                        Write("                ", field.FieldType, "v." + Access(field));
                    }
                    else if (role == Role.Absent) B("            FineCodecCapture.Absent(v." + field.Name + ");");
                    else if (role == Role.Encoded) Write("            ", field.FieldType, "v." + Access(field));
                }
                B("        }");
                B("");

                // Reader.
                B("        internal static " + cs + " R_" + name + "(FineCodecReader r, FineCodecBounds b)");
                B("        {");
                if (type.IsValueType) B("            var v = default(" + cs + ");");
                else
                {
                    B("            if (!r.Presence()) return null;");
                    B("            var v = new " + cs + "();");
                }
                foreach (var field in fields)
                {
                    Role role = RoleOf(field);
                    if (role == Role.Encoded) Read("            ", field.FieldType, "v." + Access(field));
                    else if (role == Role.LastAlias)
                    {
                        B("            bool last" + field.Name + " = r.Presence();");
                        B("            if (!last" + field.Name + ")");
                        Read("                ", field.FieldType, "v." + Access(field));
                    }
                    else if (role == Role.Absent) B("            v." + field.Name + " = null;");
                }
                foreach (var field in fields.Where(f => RoleOf(f) == Role.Alias))
                {
                    var alias = Aliases[(field.DeclaringType, field.Name)];
                    B("            v." + field.Name + " = v." + alias.Holder + "?." + alias.Member + ";");
                }
                foreach (var field in fields.Where(f => RoleOf(f) == Role.LastAlias))
                    B("            if (last" + field.Name + ") v." + field.Name + " = FineCodecCapture.ReadLastAlias(v." +
                        LastAliases[(field.DeclaringType, field.Name)] + ");");
                B("            return v;");
                B("        }");
                if (t + 1 < order.Count) B("");
            }
            S("],");
            S("\"Enums\":[");
            for (int e = 0; e < enums.Count; e++)
            {
                Type type = enums[e];
                var values = Enum.GetValues(type).Cast<object>().Select(v => Convert.ToInt32(v)).Distinct().OrderBy(v => v).ToArray();
                bool flags = type.IsDefined(typeof(FlagsAttribute), false);
                S("{\"Type\":\"" + type.FullName + "\",\"Flags\":" + (flags ? "true" : "false") + ",\"Values\":[" +
                  string.Join(",", values) + "]}" + (e + 1 < enums.Count ? "," : ""));
            }
            S("]}");

            string schemaText = schema.ToString();
            string schemaHash = FineCodec.Hex(FineCodec.Sha256(Encoding.UTF8.GetBytes(schemaText)));

            C("// <auto-generated>");
            C("// Written by FineCodecGenerator (Assets/_Project/Tests/EditMode/FineCodecGenerator.cs) from the runtime");
            C("// type graph and the schema declarations recorded in " + SchemaPath + ".");
            C("// Do not edit: FineRuntimeCodecTests regenerates this file and refuses any difference.");
            C("// </auto-generated>");
            C("namespace DungeonBuilder.M0.Gameplay.DungeonSpatial");
            C("{");
            C("    internal static partial class FineRuntimeCodec");
            C("    {");
            C("        internal const string SchemaSha256 = \"" + schemaHash + "\";");
            C("        internal const int TypeCount = " + order.Count + ";");
            C("");
            foreach (Type type in enums)
            {
                var values = Enum.GetValues(type).Cast<object>().Select(v => Convert.ToInt32(v)).Distinct().OrderBy(v => v).ToArray();
                if (type.IsDefined(typeof(FlagsAttribute), false))
                    C("        private const int " + EnumTable(type) + "Mask = " + values.Aggregate(0, (m, v) => m | v) + ";");
                else
                    C("        private static readonly int[] " + EnumTable(type) + " = { " + string.Join(", ", values) + " };");
            }
            C("");
            code.Append(body);
            C("    }");
            C("}");

            var link = new StringBuilder();
            link.Append("<!-- Root format revision 3 (4.5): keeps every runtime type and its fields under IL2CPP stripping, so the\n");
            link.Append("     reflection walk of FineExactRuntime.Difference stays complete in a player. Written by FineCodecGenerator. -->\n");
            link.Append("<linker>\n");
            foreach (var group in order.GroupBy(type => type.Assembly.GetName().Name).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                link.Append("  <assembly fullname=\"" + group.Key + "\">\n");
                foreach (Type type in group.OrderBy(type => type.FullName, StringComparer.Ordinal))
                    link.Append("    <type fullname=\"" + type.FullName.Replace('+', '/') + "\" preserve=\"all\"/>\n");
                link.Append("  </assembly>\n");
            }
            link.Append("</linker>\n");

            return new Outputs { Code = code.ToString(), Schema = schemaText, Link = link.ToString(), Types = order.ToArray() };
        }
    }
}
#endif
