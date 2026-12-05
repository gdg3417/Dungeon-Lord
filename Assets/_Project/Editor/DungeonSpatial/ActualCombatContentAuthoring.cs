#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using UnityEditor;
using UnityEngine;

namespace DungeonBuilder.M0.Editor.DungeonSpatial
{
    /// <summary>Rebuilds the pinned actual-combat resource from its immutable workbook.</summary>
    internal static class ActualCombatContentAuthoring
    {
        internal const string Invalid = "combat.actual_level.authoring_invalid";
        internal const string WorkbookSha256 = "9dde2302cd18300bcad619e8ddc568bbed09d223bce0301f836f7ce814953311";
        internal const string ResourceSha256 = "2a94d3edd849076667870a86b335b5413deeed26d19a20dac10aa3a21fcc9446";

        private const string WorkbookRelativePath = "docs/planning/decisions/evidence/2026-12-02-adventurer-combat-workshop/Dungeon_Lord_Adventurer_Combat_Balance_v0.1.xlsx";
        private const string ResourceRelativePath = "Assets/_Project/Resources/actual_level_combat.json";
        private const string SpreadsheetNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private const string PackageRelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";

        private static readonly string[] Attributes = { "STR", "DEX", "CON", "INT", "WIS", "CHA" };
        private static readonly string[] Subtypes = { "Slashing", "Piercing", "Bludgeoning", "Arcane", "Fire", "Ice", "Water", "Earth", "Lightning", "Radiant", "Necrotic" };

        private sealed class ProfileMapping
        {
            internal readonly int Row;
            internal readonly string Name;
            internal readonly string Id;
            internal readonly bool Monster;
            internal readonly bool Enabled;
            internal readonly string Positioning;

            internal ProfileMapping(int row, string name, string id, bool monster, bool enabled, string positioning)
            {
                Row = row; Name = name; Id = id; Monster = monster; Enabled = enabled; Positioning = positioning;
            }
        }

        // Stable identities and availability are intentionally explicit; geometry is
        // likewise pinned independently of range (notably Wight Lord: range one, LoS).
        private static readonly ProfileMapping[] Mappings =
        {
            new ProfileMapping(5, "Warrior", "adventurer.class.warrior", false, true, "Adjacent"),
            new ProfileMapping(6, "Cleric", "adventurer.class.cleric", false, true, "Adjacent"),
            new ProfileMapping(7, "Rogue", "adventurer.class.rogue", false, true, "Adjacent"),
            new ProfileMapping(8, "Ranger", "adventurer.class.ranger", false, true, "LineOfSight"),
            new ProfileMapping(9, "Mage", "adventurer.class.mage", false, true, "LineOfSight"),
            new ProfileMapping(10, "Goblin", "placement.option.monster.goblin", true, true, "Adjacent"),
            new ProfileMapping(11, "Goblin Archer", "combat.profile.monster.goblin_archer", true, false, "LineOfSight"),
            new ProfileMapping(12, "Goblin Spearman", "combat.profile.monster.goblin_spearman", true, false, "Adjacent"),
            new ProfileMapping(13, "Goblin Rogue", "combat.profile.monster.goblin_rogue", true, false, "Adjacent"),
            new ProfileMapping(14, "Goblin Shaman", "combat.profile.monster.goblin_shaman", true, false, "LineOfSight"),
            new ProfileMapping(15, "Crossbowman", "combat.profile.monster.crossbowman", true, false, "LineOfSight"),
            new ProfileMapping(16, "Hobgoblin", "combat.profile.monster.hobgoblin", true, false, "Adjacent"),
            new ProfileMapping(17, "Hobgoblin Tactician", "combat.profile.monster.hobgoblin_tactician", true, false, "Adjacent"),
            new ProfileMapping(18, "Bugbear", "combat.profile.monster.bugbear", true, false, "Adjacent"),
            new ProfileMapping(19, "Bugbear Crusher", "combat.profile.monster.bugbear_crusher", true, false, "Adjacent"),
            new ProfileMapping(20, "Hobgoblin Warlord", "combat.profile.monster.hobgoblin_warlord", true, false, "Adjacent"),
            new ProfileMapping(21, "Skeleton", "placement.option.monster.skeleton", true, true, "Adjacent"),
            new ProfileMapping(22, "Skeleton Warrior", "combat.profile.monster.skeleton_warrior", true, false, "Adjacent"),
            new ProfileMapping(23, "Skeleton Archer", "combat.profile.monster.skeleton_archer", true, false, "LineOfSight"),
            new ProfileMapping(24, "Boneguard", "combat.profile.monster.boneguard", true, false, "Adjacent"),
            new ProfileMapping(25, "Zombie", "combat.profile.monster.zombie", true, false, "Adjacent"),
            new ProfileMapping(26, "Zombie Ravager", "combat.profile.monster.zombie_ravager", true, false, "Adjacent"),
            new ProfileMapping(27, "Zombie Bulwark", "combat.profile.monster.zombie_bulwark", true, false, "Adjacent"),
            new ProfileMapping(28, "Wight", "combat.profile.monster.wight", true, false, "Adjacent"),
            new ProfileMapping(29, "Wight Sentinel", "combat.profile.monster.wight_sentinel", true, false, "Adjacent"),
            new ProfileMapping(30, "Wight Reaper", "combat.profile.monster.wight_reaper", true, false, "Adjacent"),
            new ProfileMapping(31, "Ghoul", "combat.profile.monster.ghoul", true, false, "Adjacent"),
            new ProfileMapping(32, "Wight Lord", "combat.profile.monster.wight_lord", true, false, "LineOfSight")
        };

        private sealed class Workbook
        {
            private readonly Dictionary<string, Dictionary<string, string>> sheets;

            internal Workbook(byte[] bytes)
            {
                sheets = ReadSheets(bytes);
            }

            internal string Cell(string sheet, string address)
            {
                if (!sheets.TryGetValue(sheet, out Dictionary<string, string> cells) ||
                    !cells.TryGetValue(address, out string value) || string.IsNullOrEmpty(value))
                    throw new InvalidDataException(Invalid);
                return value;
            }

            internal decimal Number(string sheet, string address)
            {
                if (!decimal.TryParse(Cell(sheet, address), NumberStyles.Float, CultureInfo.InvariantCulture,
                        out decimal value))
                    throw new InvalidDataException(Invalid);
                return value;
            }
        }

        internal static byte[] Generate()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string workbookPath = Path.Combine(root, WorkbookRelativePath.Replace('/', Path.DirectorySeparatorChar));
            byte[] workbookBytes = File.ReadAllBytes(workbookPath);
            if (!string.Equals(Hash(workbookBytes), WorkbookSha256, StringComparison.Ordinal))
                throw new InvalidDataException(Invalid);

            Workbook workbook = new Workbook(workbookBytes);
            ValidateWorkbookRows(workbook);
            string json = WriteJson(workbook);
            byte[] generated = new UTF8Encoding(false, true).GetBytes(json);
            if (!string.Equals(Hash(generated), ResourceSha256, StringComparison.Ordinal))
                throw new InvalidDataException(Invalid);
            return generated;
        }

        internal static bool ValidateInstalled(out string detail)
        {
            try
            {
                byte[] generated = Generate();
                string root = Directory.GetParent(Application.dataPath).FullName;
                string resourcePath = Path.Combine(root, ResourceRelativePath.Replace('/', Path.DirectorySeparatorChar));
                byte[] installed = File.ReadAllBytes(resourcePath);
                byte[] normalized = NormalizeLf(installed);
                if (!normalized.SequenceEqual(generated))
                {
                    detail = "CombatWorkbookResourceMismatch";
                    return false;
                }

                TextAsset runtime = Resources.Load<TextAsset>("actual_level_combat");
                if (runtime == null || !NormalizeLf(runtime.bytes).SequenceEqual(generated))
                {
                    detail = "CombatResourceImportMismatch";
                    return false;
                }

                detail = string.Empty;
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
                                              exception is InvalidDataException || exception is XmlException ||
                                              exception is ArgumentException || exception is OverflowException)
            {
                detail = exception is InvalidDataException && exception.Message == Invalid ? Invalid : "CombatAuthoringSourceInvalid";
                return false;
            }
        }

        internal static void ExportProductionResource()
        {
            byte[] generated = Generate();
            string root = Directory.GetParent(Application.dataPath).FullName;
            string destination = Path.Combine(root, ResourceRelativePath.Replace('/', Path.DirectorySeparatorChar));
            byte[] current = File.ReadAllBytes(destination);
            if (!string.Equals(Hash(NormalizeLf(current)), ResourceSha256, StringComparison.Ordinal))
                throw new InvalidDataException(Invalid);
            if (current.SequenceEqual(generated)) return;

            string temporary = destination + ".authoring.tmp";
            try
            {
                File.WriteAllBytes(temporary, generated);
                File.Replace(temporary, destination, null);
                AssetDatabase.ImportAsset(ResourceRelativePath, ImportAssetOptions.ForceUpdate);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private static void ValidateWorkbookRows(Workbook workbook)
        {
            foreach (ProfileMapping mapping in Mappings)
                if (!string.Equals(workbook.Cell("Profiles", "A" + mapping.Row), mapping.Name, StringComparison.Ordinal) ||
                    !string.Equals(workbook.Cell("Resistances", "A" + mapping.Row), mapping.Name, StringComparison.Ordinal))
                    throw new InvalidDataException(Invalid);
            if (Mappings.Length != 28 || Mappings.Select(value => value.Id).Distinct(StringComparer.Ordinal).Count() != 28)
                throw new InvalidDataException(Invalid);
        }

        private static string WriteJson(Workbook workbook)
        {
            var output = new StringBuilder(32768);
            output.Append("{\n  \"Version\": 1,\n  \"WorkbookSha256\": \"").Append(WorkbookSha256).Append("\",\n  \"Subtypes\": [\n");
            for (int i = 0; i < Subtypes.Length; i++)
                output.Append("    \"").Append(Subtypes[i]).Append(i + 1 == Subtypes.Length ? "\"\n" : "\",\n");
            output.Append("  ],\n");
            AppendNumber(output, "HpCon", Control(workbook, "HP / CON", 5), true);
            AppendNumber(output, "AttackWeight", Control(workbook, "Primary attack weight", 6), true);
            AppendNumber(output, "PhysicalDex", Control(workbook, "DEX physical weight", 7), true);
            AppendNumber(output, "PhysicalWeight", Control(workbook, "Physical secondary weight", 8), true);
            AppendNumber(output, "MagicalDex", Control(workbook, "DEX magical weight", 9), true);
            AppendNumber(output, "MagicalWeight", Control(workbook, "Magical secondary weight", 10), true);
            AppendNumber(output, "InitiativeDex", Control(workbook, "Initiative / DEX", 11), true);
            AppendNumber(output, "SubtypeCap", Control(workbook, "Subtype cap", 12), true);
            AppendNumber(output, "WeaknessCap", Control(workbook, "Weakness cap", 13), true);
            AppendNumber(output, "CombinedCap", Control(workbook, "Combined cap", 14), true);
            AppendNumber(output, "WithdrawalRounds", Control(workbook, "No-progress rounds", 15), true);
            AppendNumber(output, "DeathPerLevel", Control(workbook, "Death mana / level", 18), true);
            AppendNumber(output, "EliteFactor", Control(workbook, "Elite multiplier", 19), true);
            output.Append("  \"ActionCoefficients\": [\n");
            int[] coefficientRows = { 22, 23, 24, 25, 26 };
            string[] coefficientNames = { "Ordinary melee coefficient", "Ordinary ranged coefficient", "Ordinary magic coefficient", "Physical skill coefficient", "Magical skill coefficient" };
            for (int i = 0; i < coefficientRows.Length; i++)
            {
                string number = Control(workbook, coefficientNames[i], coefficientRows[i]);
                output.Append("    ").Append(number).Append(i + 1 == coefficientRows.Length ? "\n" : ",\n");
            }
            output.Append("  ],\n");
            AppendNumber(output, "MonsterFactor", Control(workbook, "Monster contribution", 27), true);
            output.Append("  \"Profiles\": [\n");

            ProfileMapping[] ordered = Mappings.OrderBy(value => value.Id, StringComparer.Ordinal).ToArray();
            for (int i = 0; i < ordered.Length; i++)
            {
                AppendProfile(output, workbook, ordered[i], i + 1 == ordered.Length);
            }
            output.Append("  ]\n}\n");
            return output.ToString();
        }

        private static string Control(Workbook workbook, string label, int expectedRow)
        {
            if (!string.Equals(workbook.Cell("Controls", "A" + expectedRow), label, StringComparison.Ordinal))
                throw new InvalidDataException(Invalid);
            string raw = workbook.Cell("Controls", "B" + expectedRow);
            if (!decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                throw new InvalidDataException(Invalid);
            return raw;
        }

        private static void AppendNumber(StringBuilder output, string property, string number, bool comma)
        {
            output.Append("  \"").Append(property).Append("\": ").Append(number).Append(comma ? ",\n" : "\n");
        }

        private static void AppendProfile(StringBuilder output, Workbook workbook, ProfileMapping mapping, bool last)
        {
            int row = mapping.Row;
            string profileSheet = "Profiles";
            string resistanceSheet = "Resistances";
            string subtype = workbook.Cell(profileSheet, "Y" + row);
            int subtypeIndex = Array.IndexOf(Subtypes, subtype);
            if (subtypeIndex < 0) throw new InvalidDataException(Invalid);
            string category = subtypeIndex < 3 ? "Physical" : "Magical";

            output.Append("    {\n      \"SourceRow\": ").Append(row).Append(",\n");
            AppendString(output, "Id", mapping.Id, true, 6);
            output.Append("      \"Monster\": ").Append(mapping.Monster ? "true" : "false").Append(",\n");
            output.Append("      \"Enabled\": ").Append(mapping.Enabled ? "true" : "false").Append(",\n");
            AppendArray(output, "Start", workbook, profileSheet, row, "D", 6, true);
            AppendArray(output, "Growth", workbook, profileSheet, row, "J", 6, true);
            AppendNumberProperty(output, "HpAnchor", workbook.Cell(profileSheet, "Q" + row), true);
            AppendString(output, "AttackAttribute", workbook.Cell(profileSheet, "R" + row), true, 6);
            AppendNumberProperty(output, "AttackAnchor", workbook.Cell(profileSheet, "S" + row), true);
            AppendString(output, "PhysicalSecondary", workbook.Cell(profileSheet, "T" + row), true, 6);
            AppendNumberProperty(output, "PhysicalInnate", workbook.Cell(profileSheet, "U" + row), true);
            AppendString(output, "MagicalSecondary", workbook.Cell(profileSheet, "V" + row), true, 6);
            AppendNumberProperty(output, "MagicalInnate", workbook.Cell(profileSheet, "W" + row), true);
            AppendNumberProperty(output, "InitiativeAnchor", workbook.Cell(profileSheet, "X" + row), true);
            AppendString(output, "Subtype", subtype, true, 6);
            AppendNumberProperty(output, "Range", workbook.Cell(profileSheet, "Z" + row), true);
            AppendString(output, "Action", workbook.Cell(profileSheet, "AA" + row), true, 6);
            AppendArray(output, "SubtypeReductions", workbook, resistanceSheet, row, "B", Subtypes.Length, true);
            AppendNumberProperty(output, "WoundedThreshold", workbook.Cell(profileSheet, "AG" + row), true);
            AppendNumberProperty(output, "WoundedMitigation", workbook.Cell(profileSheet, "AH" + row), true);
            AppendString(output, "Ability", workbook.Cell(profileSheet, "AI" + row), true, 6);
            AppendString(output, "Category", category, true, 6);
            AppendString(output, "Positioning", mapping.Positioning, false, 6);
            output.Append("    }").Append(last ? "\n" : ",\n");
        }

        private static void AppendArray(StringBuilder output, string property, Workbook workbook, string sheet,
            int row, string startColumn, int count, bool comma)
        {
            output.Append("      \"").Append(property).Append("\": [\n");
            for (int i = 0; i < count; i++)
            {
                string value = workbook.Cell(sheet, Column(startColumn, i) + row);
                if (!decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                    throw new InvalidDataException(Invalid);
                output.Append("        ").Append(value).Append(i + 1 == count ? "\n" : ",\n");
            }
            output.Append("      ]").Append(comma ? ",\n" : "\n");
        }

        private static void AppendNumberProperty(StringBuilder output, string property, string value, bool comma)
        {
            if (!decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                throw new InvalidDataException(Invalid);
            output.Append("      \"").Append(property).Append("\": ").Append(value).Append(comma ? ",\n" : "\n");
        }

        private static void AppendString(StringBuilder output, string property, string value, bool comma, int indent)
        {
            output.Append(' ', indent).Append('\"').Append(property).Append("\": \"")
                .Append(value.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('\"')
                .Append(comma ? ",\n" : "\n");
        }

        private static string Column(string start, int offset)
        {
            int value = 0;
            foreach (char c in start) value = value * 26 + c - 'A' + 1;
            value += offset;
            string result = string.Empty;
            while (value > 0)
            {
                value--;
                result = (char)('A' + value % 26) + result;
                value /= 26;
            }
            return result;
        }

        private static Dictionary<string, Dictionary<string, string>> ReadSheets(byte[] bytes)
        {
            using (var stream = new MemoryStream(bytes, false))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, false))
            {
                XmlDocument workbook = ReadXml(archive, "xl/workbook.xml");
                XmlDocument relationships = ReadXml(archive, "xl/_rels/workbook.xml.rels");
                List<string> shared = ReadSharedStrings(archive);
                var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
                XmlNamespaceManager manager = Namespaces(workbook);
                XmlNamespaceManager relManager = Namespaces(relationships);
                foreach (XmlNode sheet in workbook.SelectNodes("//s:sheet", manager))
                {
                    string relationshipId = sheet.Attributes["id", RelationshipsNamespace]?.Value;
                    XmlNode relationship = relationships.SelectSingleNode("//p:Relationship[@Id='" + relationshipId + "']", relManager);
                    if (relationship == null || string.Equals(relationship.Attributes["TargetMode"]?.Value, "External", StringComparison.Ordinal))
                        throw new InvalidDataException(Invalid);
                    string target = relationship.Attributes["Target"]?.Value ?? string.Empty;
                    string entryPath = NormalizeEntryPath(target.StartsWith("/", StringComparison.Ordinal)
                        ? target.Substring(1) : "xl/" + target);
                    XmlDocument document = ReadXml(archive, entryPath);
                    var cells = new Dictionary<string, string>(StringComparer.Ordinal);
                    XmlNamespaceManager sheetManager = Namespaces(document);
                    foreach (XmlNode cell in document.SelectNodes("//s:sheetData/s:row/s:c", sheetManager))
                    {
                        string address = cell.Attributes["r"]?.Value;
                        XmlNode value = cell.SelectSingleNode("s:v", sheetManager);
                        if (string.IsNullOrEmpty(address) || value == null) continue;
                        string text = value.InnerText;
                        if (string.Equals(cell.Attributes["t"]?.Value, "s", StringComparison.Ordinal))
                        {
                            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int index) ||
                                index < 0 || index >= shared.Count) throw new InvalidDataException(Invalid);
                            text = shared[index];
                        }
                        cells.Add(address, text);
                    }
                    result.Add(sheet.Attributes["name"]?.Value ?? throw new InvalidDataException(Invalid), cells);
                }
                return result;
            }
        }

        private static List<string> ReadSharedStrings(ZipArchive archive)
        {
            XmlDocument document = ReadXml(archive, "xl/sharedStrings.xml");
            XmlNamespaceManager manager = Namespaces(document);
            return document.SelectNodes("//s:si", manager).Cast<XmlNode>()
                .Select(item => string.Concat(item.SelectNodes(".//s:t", manager).Cast<XmlNode>().Select(text => text.InnerText)))
                .ToList();
        }

        private static XmlDocument ReadXml(ZipArchive archive, string path)
        {
            ZipArchiveEntry entry = archive.GetEntry(path);
            if (entry == null) throw new InvalidDataException(Invalid);
            var document = new XmlDocument { XmlResolver = null };
            using (Stream input = entry.Open()) document.Load(input);
            return document;
        }

        private static XmlNamespaceManager Namespaces(XmlDocument document)
        {
            var manager = new XmlNamespaceManager(document.NameTable);
            manager.AddNamespace("s", SpreadsheetNamespace);
            manager.AddNamespace("p", PackageRelationshipsNamespace);
            return manager;
        }

        private static string NormalizeEntryPath(string path)
        {
            string normalized = path.Replace('\\', '/');
            if (normalized.Split('/').Any(segment => segment == "..")) throw new InvalidDataException(Invalid);
            return normalized;
        }

        private static byte[] NormalizeLf(byte[] bytes)
        {
            string text = new UTF8Encoding(false, true).GetString(bytes).Replace("\r\n", "\n");
            return new UTF8Encoding(false, true).GetBytes(text);
        }

        private static string Hash(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(bytes).Select(value => value.ToString("x2", CultureInfo.InvariantCulture)));
        }
    }
}
#endif
