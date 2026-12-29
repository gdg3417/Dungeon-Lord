#if UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine;

namespace DungeonBuilder.M0.Editor.DungeonSpatial
{
    // Isolated export. The frozen production manifest and all coarse runtime consumers stay separate.
    public static class FineGeometryAuthoring
    {
        public const string InputPath = "ContentAuthoring/DungeonSpatialFineGeometry/fine_geometry.csv";
        public const string OutputPath = "Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json";

        [Serializable]
        private sealed class Export
        {
            public string Schema = "dungeon_spatial_fine_geometry";
            public int Version = 5;
            public string SourceSha256;
            public string Status = "feasibility_fixture";
            public Row[] Rows;
        }

        [Serializable]
        internal sealed class Row
        {
            public string Id;
            public string Kind;
            public string ProfileId;
            public int[] Values;
        }

        internal static byte[] Build(byte[] input)
        {
            string csv = new UTF8Encoding(false, true).GetString(input).Replace("\r\n", "\n");
            if (!StrictCsv.TryParse(csv, out var rows) || rows.Count < 2 ||
                !rows[0].SequenceEqual(new[] { "Id", "Kind", "A", "B", "C", "D", "E", "F", "G" }))
                throw new InvalidDataException("fine.authoring.invalid_csv");
            var content = rows.Skip(1).Select(Parse).OrderBy(row => row.Kind, StringComparer.Ordinal)
                .ThenBy(row => row.Id, StringComparer.Ordinal).ThenBy(row => row.ProfileId, StringComparer.Ordinal).ToArray();
            if (content.GroupBy(row => (IsAttack(row.Kind) ? "Attack" : row.Kind, row.Id, row.ProfileId))
                .Any(group => group.Count() != 1))
                throw new InvalidDataException("fine.authoring.duplicate_id");
            var actors = content.Where(row => row.Kind == "Actor").ToDictionary(row => row.Id, StringComparer.Ordinal);
            var profiles = content.Where(row => IsAttack(row.Kind)).ToLookup(row => row.Id, StringComparer.Ordinal);
            if (profiles.Any(group => !actors.ContainsKey(group.Key)) || actors.Any(pair =>
                !profiles.Contains(pair.Key) || profiles[pair.Key].Any(row => row.Values[1] > pair.Value.Values[3])))
                throw new InvalidDataException("fine.authoring.invalid_attack");
            foreach (var trigger in content.Where(row => row.Kind == "Trigger"))
            {
                if (!content.Any(row => row.Kind == "Trap" && row.Id == trigger.Id))
                    throw new InvalidDataException("fine.authoring.orphan_trigger");
            }
            if (content.Where(row => row.Kind == "Trap").Any(trap =>
                !content.Any(row => row.Kind == "Trigger" && row.Id == trap.Id)))
                throw new InvalidDataException("fine.authoring.missing_trigger");
            var retreat = content.Where(row => row.Kind == "RetreatPolicy").ToArray();
            if (retreat.Length != 1)
                throw new InvalidDataException("fine.authoring.invalid_retreat_policy_count");
            ReadPolicy(retreat[0]);
            // The size of a monster stands twice: as a walking body and as the space it takes in a room. Both must agree.
            foreach (var monster in content.Where(row => row.Kind == "Monster"))
                if (!actors.TryGetValue(monster.Id, out var body) || body.Values[0] != monster.Values[1] || body.Values[1] != monster.Values[2])
                    throw new InvalidDataException("fine.authoring.body_sizes_disagree");
            // Every monster says how far it notices, and there is one value each for the sight of adventurers, the way back of
            // monsters and the patience of a party.
            if (!content.Where(row => row.Kind == "Monster").Select(row => row.Id).SequenceEqual(content.Where(row => row.Kind == "Notice").Select(row => row.Id)))
                throw new InvalidDataException("fine.authoring.invalid_notice");
            if (new[] { ("Sight", "adventurer.sight"), ("MonsterReturn", "monster.return"), ("PartyPatience", "party.patience") }.Any(value =>
                !content.Where(row => row.Kind == value.Item1).Select(row => row.Id).SequenceEqual(new[] { value.Item2 }))) throw new InvalidDataException("fine.authoring.invalid_walking_value_count");
            return ProductionSpatialGeneratedSetParser.SerializeCanonical(new Export
            {
                SourceSha256 = SpatialContractSha256.Compute(Encoding.UTF8.GetBytes(csv)),
                Rows = content
            });
        }

        private static Row Parse(string[] cells)
        {
            if (cells.Length != 9 || !ValidId(cells[0]))
                throw new InvalidDataException("fine.authoring.invalid_id");

            string kind = cells[1];
            int count;
            switch (kind)
            {
                case "Actor": count = 5; break;
                case "Trigger": count = 2; break;
                case "Notice":
                case "Sight":
                case "PartyPatience":
                case "RetreatPolicy": count = 1; break;
                case "MonsterReturn": count = 2; break;
                case "Monster":
                case "Trap":
                case "Loot": count = 6; break;
                case "Room":
                case "Melee":
                case "Projectile":
                case "Manifested": count = 3; break;
                case "Timing": count = 7; break;
                default: throw new InvalidDataException("fine.authoring.invalid_kind");
            }
            var values = new int[count];
            for (int i = 0; i < count; i++)
            {
                bool flag = (kind == "Monster" || kind == "Trap" || kind == "Loot") && i >= 3;
                if (!int.TryParse(cells[i + 2], NumberStyles.None, CultureInfo.InvariantCulture, out int value) ||
                    cells[i + 2] != value.ToString(CultureInfo.InvariantCulture) ||
                    (flag ? value < 0 || value > 1 : value <= 0))
                    throw new InvalidDataException("fine.authoring.invalid_value");
                values[i] = value;
            }
            bool attack = IsAttack(kind);
            string profile = attack ? (cells[5].Length == 0 ? "ordinary" : cells[5]) : "";
            if ((attack && !ValidId(profile)) || cells.Skip(2 + count + (attack ? 1 : 0)).Any(cell => cell.Length != 0) ||
                (kind == "Actor" && values[4] > values[3]))
                throw new InvalidDataException("fine.authoring.invalid_value");
            return new Row { Id = cells[0], Kind = kind, ProfileId = profile, Values = values };
        }

        private static bool IsAttack(string kind) => kind == "Melee" || kind == "Projectile" || kind == "Manifested";

        private static bool ValidId(string id) => id.Length != 0 && id.All(ch =>
            (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '.' || ch == '_');

        internal static FineAttackProfile ReadVerifiedAttack(byte[] source, byte[] exported, string actor, string profile)
        {
            var row = ReadVerifiedRows(source, exported).SingleOrDefault(item =>
                item.Id == actor && item.ProfileId == profile && IsAttack(item.Kind));
            if (row == null) throw new InvalidDataException("fine.authoring.unknown_attack");
            return new FineAttackProfile((FineDeliveryKind)Enum.Parse(typeof(FineDeliveryKind), row.Kind),
                row.Values[0], row.Values[1], row.Values[2]);
        }

        internal static FineRetreatPolicy ReadVerifiedRetreatPolicy(byte[] source, byte[] exported) =>
            ReadPolicy(ReadVerifiedRows(source, exported).Single(row => row.Kind == "RetreatPolicy"));

        private static FineRetreatPolicy ReadPolicy(Row row)
        {
            try
            {
                return FineRetreatPolicy.Resolve(row.Id, row.Values[0]);
            }
            catch (ArgumentException exception)
            {
                throw new InvalidDataException("fine.authoring.unsupported_retreat_policy", exception);
            }
        }

        internal static Row[] ReadVerifiedRows(byte[] source, byte[] exported)
        {
            if (!Build(source).SequenceEqual(exported)) throw new InvalidDataException("fine.authoring.export_mismatch");
            return JsonUtility.FromJson<Export>(Encoding.UTF8.GetString(exported)).Rows;
        }

        public static void ExportForFeasibility()
        {
            byte[] candidate = Build(File.ReadAllBytes(InputPath));
            if (File.Exists(OutputPath) && File.ReadAllBytes(OutputPath).SequenceEqual(candidate)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
            string temporary = OutputPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temporary, candidate);
                if (File.Exists(OutputPath)) File.Replace(temporary, OutputPath, null);
                else File.Move(temporary, OutputPath);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
            Debug.Log("Fine geometry feasibility export written.");
        }
    }
}
#endif
